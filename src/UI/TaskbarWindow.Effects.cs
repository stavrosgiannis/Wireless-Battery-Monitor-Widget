using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Animation;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using Wireless_Battery_Monitor_Widget.Services.Settings;

namespace Wireless_Battery_Monitor_Widget.UI
{
    /// <summary>
    /// Animations of the pill: the connect / disconnect effect ("Aufblitzen": two short highlights in the
    /// accent color; "Einblenden": fade in, and out when the device goes) and the pulse of low devices
    /// (in short bursts, only while the pill is seen; see <see cref="PillActivity"/>).
    /// A device that goes stays in the pill as a "ghost" for its exit animation. Nothing happens on the
    /// first render, nor while devices come and go anyway (after start and resume, see BatteryAlerts).
    /// All animations change opacity only: they run on the compositor, not the UI thread.
    /// </summary>
    public sealed partial class TaskbarWindow
    {
        private const double PulseMinOpacity = 0.35;
        private const double FlashOpacity = 0.6;
        private static readonly Duration PulseDuration = new(TimeSpan.FromMilliseconds(900));
        private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(450);
        private static readonly TimeSpan FlashDuration = TimeSpan.FromMilliseconds(900);
        private static readonly TimeSpan GhostSlack = TimeSpan.FromMilliseconds(100);

        /// <summary>A device that went; <see cref="Index"/> is where it was, so it fades out in place.</summary>
        private sealed record Ghost(WirelessDevice Device, int Index, DateTime Until);

        private readonly DispatcherQueueTimer _pulseTimer; // the next burst of the low devices' pulse
        private readonly List<Storyboard> _pulses = [];   // of the low segments now in the pill
        private bool _pulsesActive;
        private readonly HashSet<string> _entering = [];
        private readonly List<Ghost> _ghosts = [];
        private DispatcherQueueTimer? _ghostTimer;
        private List<WirelessDevice>? _shownDevices; // null until the first render

        /// <summary>Notes which devices just came (they animate in) and which went (they become ghosts).</summary>
        private void NoticeConnections(List<WirelessDevice> shown)
        {
            var before = _shownDevices;
            _shownDevices = shown;
            _entering.Clear();
            if (before is null || _effect == ConnectionEffect.None || _isQuiet()) return;

            var ids = shown.Select(d => d.Id).ToHashSet();
            var previous = before.Select(d => d.Id).ToHashSet();
            _entering.UnionWith(ids.Where(id => !previous.Contains(id)));

            var until = DateTime.Now + ExitDuration();
            for (int i = 0; i < before.Count; i++)
            {
                if (!ids.Contains(before[i].Id)) _ghosts.Add(new Ghost(before[i], i, until));
            }
            if (_ghosts.Count > 0) ScheduleGhostRemoval();
        }

        /// <summary>The devices to draw: the connected ones, with ghosts back at their old places.</summary>
        private List<PillItem> PillItems(List<WirelessDevice> shown)
        {
            var items = shown.Select(d => new PillItem(d, IsGhost: false)).ToList();
            foreach (var ghost in _ghosts.Where(g => !shown.Any(d => d.Id == g.Device.Id)).OrderBy(g => g.Index))
                items.Insert(Math.Min(ghost.Index, items.Count), new PillItem(ghost.Device, IsGhost: true));
            return items;
        }

        private void ScheduleGhostRemoval()
        {
            if (_ghostTimer is null)
            {
                _ghostTimer = DispatcherQueue.CreateTimer();
                _ghostTimer.IsRepeating = false;
                _ghostTimer.Tick += (_, _) =>
                {
                    _ghosts.RemoveAll(g => g.Until <= DateTime.Now + GhostSlack);
                    if (_ghosts.Count > 0) ScheduleGhostRemoval();
                    Render(_monitor.Devices);
                };
            }
            _ghostTimer.Interval = _ghosts.Min(g => g.Until) - DateTime.Now + GhostSlack;
            _ghostTimer.Start();
        }

        private TimeSpan ExitDuration() => _effect == ConnectionEffect.Flash ? FlashDuration + FadeDuration : FadeDuration;

        /// <summary>Plays the connect effect on every device of the pill ("Vorschau").</summary>
        public void PreviewConnectionEffect()
        {
            foreach (var segment in _segments) PlayEntry(segment.Cell, segment.Flash, onLoad: false);
        }

        /// <param name="onLoad">Start once the element is shown (new segments); otherwise right away.</param>
        private void PlayEntry(FrameworkElement cell, UIElement flash, bool onLoad)
        {
            var storyboard = new Storyboard();
            switch (_effect)
            {
                case ConnectionEffect.Flash:
                    storyboard.Children.Add(FlashAnimation(flash));
                    break;
                case ConnectionEffect.Fade:
                    cell.Opacity = 0; // not even one frame at full opacity
                    storyboard.Children.Add(Fade(cell, 0, 1, TimeSpan.Zero));
                    break;
                default:
                    return;
            }
            Begin(cell, storyboard, onLoad);
        }

        /// <summary>A ghost: the flash, then fading out; or only fading out.</summary>
        private void PlayExit(FrameworkElement cell, UIElement flash)
        {
            var storyboard = new Storyboard();
            var fadeStart = TimeSpan.Zero;
            if (_effect == ConnectionEffect.Flash)
            {
                storyboard.Children.Add(FlashAnimation(flash));
                fadeStart = FlashDuration;
            }
            storyboard.Children.Add(Fade(cell, 1, 0, fadeStart));
            Begin(cell, storyboard, onLoad: true);
        }

        private static void Begin(FrameworkElement cell, Storyboard storyboard, bool onLoad)
        {
            if (!onLoad)
            {
                storyboard.Begin();
                return;
            }
            void OnLoaded(object sender, RoutedEventArgs e)
            {
                cell.Loaded -= OnLoaded;
                storyboard.Begin();
            }
            cell.Loaded += OnLoaded;
        }

        /// <summary>Two short highlights: up, down, up, down.</summary>
        private static DoubleAnimationUsingKeyFrames FlashAnimation(UIElement flash)
        {
            var animation = new DoubleAnimationUsingKeyFrames();
            foreach (var (ms, opacity) in new (int, double)[] { (0, 0), (120, FlashOpacity), (420, 0), (540, FlashOpacity), (900, 0) })
                animation.KeyFrames.Add(new LinearDoubleKeyFrame { KeyTime = TimeSpan.FromMilliseconds(ms), Value = opacity });
            Storyboard.SetTarget(animation, flash);
            Storyboard.SetTargetProperty(animation, nameof(UIElement.Opacity));
            return animation;
        }

        private static DoubleAnimation Fade(UIElement target, double from, double to, TimeSpan begin)
        {
            var animation = new DoubleAnimation
            {
                From = from,
                To = to,
                BeginTime = begin,
                Duration = new Duration(FadeDuration),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.HoldEnd,
            };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, nameof(UIElement.Opacity));
            return animation;
        }

        /// <summary>
        /// Gently pulses a low segment's content while it is in the pill: <see cref="PillActivity.PulseCycles"/>
        /// pulses (opacity 1 → 0.35 → 1, 0.9 s each way) at once, then a burst every
        /// <see cref="PillActivity.PulseBurstInterval"/>, never while the pill is hidden or nobody sees it.
        /// An endless animation would keep the compositor drawing frames for hours.
        /// </summary>
        private void Pulse(FrameworkElement target)
        {
            var animation = new DoubleAnimation
            {
                From = 1,
                To = PulseMinOpacity,
                Duration = PulseDuration,
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(PillActivity.PulseCycles),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, nameof(UIElement.Opacity));
            var storyboard = new Storyboard { Children = { animation } };
            target.Loaded += (_, _) =>
            {
                if (_pulses.Contains(storyboard)) return;
                _pulses.Add(storyboard);
                if (_pulsesActive) storyboard.Begin();
                SetPulsesActive(_pulsesActive); // starts the burst timer for the first low segment
            };
            target.Unloaded += (_, _) =>
            {
                storyboard.Stop();
                _pulses.Remove(storyboard);
                SetPulsesActive(_pulsesActive); // stops the burst timer after the last one
            };
        }

        /// <summary>Plays a burst on every low segment, or stops them (back to full opacity) and their timer.</summary>
        private void SetPulsesActive(bool active)
        {
            bool resumed = active && !_pulsesActive;
            _pulsesActive = active;
            if (!active)
            {
                _pulseTimer.Stop();
                foreach (var storyboard in _pulses) storyboard.Stop();
                return;
            }
            if (_pulses.Count == 0)
            {
                _pulseTimer.Stop();
                return;
            }
            if (resumed) BeginPulses(); // shown again: pulse right away
            else if (!_pulseTimer.IsRunning) _pulseTimer.Start();
        }

        /// <summary>A burst on every low segment; the next one follows after the interval.</summary>
        private void BeginPulses()
        {
            if (_isClosed || !_pulsesActive || _pulses.Count == 0)
            {
                _pulseTimer.Stop();
                return;
            }
            foreach (var storyboard in _pulses) storyboard.Begin();
            _pulseTimer.Stop(); // restart the interval
            _pulseTimer.Start();
        }
    }
}
