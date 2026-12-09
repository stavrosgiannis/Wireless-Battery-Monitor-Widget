using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Core.Devices;
using static Wireless_Battery_Monitor_Widget.Tests.Fakes.Devices;

namespace Wireless_Battery_Monitor_Widget.Tests.Core;

public class ValueListTests
{
    [Fact]
    public void Same_items_are_equal_with_the_same_hash()
    {
        var a = new ValueList<int>([1, 2, 3]);
        var b = new ValueList<int>([1, 2, 3]);
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Order_and_length_matter()
    {
        Assert.NotEqual(new ValueList<int>([1, 2, 3]), new ValueList<int>([3, 2, 1]));
        Assert.NotEqual(new ValueList<int>([1, 2]), new ValueList<int>([1, 2, 3]));
        Assert.False(new ValueList<int>([1]).Equals(null));
    }

    [Fact]
    public void Empty_equals_a_new_empty_list()
    {
        Assert.Equal(ValueList<int>.Empty, new ValueList<int>([]));
        Assert.Empty(ValueList<int>.Empty);
    }

    [Fact]
    public void Is_a_copy_of_its_source()
    {
        var source = new List<int> { 1, 2 };
        var list = new ValueList<int>(source);
        source.Add(3);
        Assert.Equal(2, list.Count);
        Assert.Equal(2, list[1]);
    }

    [Fact]
    public void Devices_with_equal_extra_batteries_are_equal()
    {
        // This is what lets providers skip DevicesChanged when nothing changed.
        ExtraBattery Spare() => new(ExtraBatteryKind.ChargingSlot, new BatteryState(50, true));
        var a = Device("x") with { ExtraBatteries = new([Spare()]) };
        var b = Device("x") with { ExtraBatteries = new([Spare()]) };
        Assert.Equal(a, b);
        Assert.NotEqual(a, b with { ExtraBatteries = ValueList<ExtraBattery>.Empty });
    }
}
