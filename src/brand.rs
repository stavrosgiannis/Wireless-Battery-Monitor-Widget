//! What makes this program "Wireless Battery Monitor": its name and the few texts that differ from
//! BatteryHub, the project it is based on.
//!
//! The sources and `lang/*.txt` keep BatteryHub's texts as they are, so a newer BatteryHub version
//! can be merged without a conflict in every language file. `i18n` passes each text through `text`
//! on its way to the screen (see docs/UPSTREAM.md).

pub const NAME: &str = "Wireless Battery Monitor";
/// Publisher in Settings > Apps.
pub const PUBLISHER: &str = "stavrosgiannis";

/// The page of BatteryHub, the project this one is based on.
pub const UPSTREAM_URL: &str = "https://github.com/ferloom/Wireless-Device-Battery-Monitor";
/// The BatteryHub version this build is based on (the VERSION file, set by build.rs).
pub const UPSTREAM_VERSION: &str = env!("BH_UPSTREAM_VERSION");

/// Texts that speak about BatteryHub itself, not about this program.
const ABOUT_BATTERYHUB: &[&str] = &[
    "The original BatteryHub ({path}) is separate and stays as it is.",
    // The page of its authors, and the link to its website in the settings.
    "Go to the BatteryHub website",
    "Everyone who helped build BatteryHub",
    "Another version of BatteryHub (C++) is running. Only one can run at a time.\n\nClose it and use this one?",
];

/// A text that says something else here than in BatteryHub. Languages other than German show the
/// English one.
struct Own {
    /// The English text in the sources and in lang/en.txt.
    key: &'static str,
    en: &'static str,
    de: &'static str,
}

const OWN: &[Own] = &[
    // Device requests go to this project's GitHub issues, not to BatteryHub's Discord.
    Own {
        key: "Is one of your devices not shown? Pick it below. Send copies what is shown here and opens the device-requests forum on BatteryHub's Discord: make a new post for the device and paste it there.",
        en: "Is one of your devices not shown? Pick it below. Send opens a GitHub issue filled in with what is shown here. Nothing is sent until you press Submit there. The issue is public.",
        de: "Wird eines deiner Geräte nicht angezeigt? Wähle es unten aus. Senden öffnet ein GitHub-Issue mit dem, was hier steht. Gesendet wird erst, wenn du dort auf Submit klickst. Das Issue ist öffentlich.",
    },
    Own {
        key: "This is exactly what will be copied for Discord:",
        en: "This is exactly what the GitHub issue will say:",
        de: "Genau das wird im GitHub-Issue stehen:",
    },
    Own {
        key: "Copied! Discord opens the device-requests forum: click New Post, use the device's name as the title, paste the request (Ctrl+V) and post it. Thank you!",
        en: "GitHub opens with the request filled in. Check it and press Submit. Thank you!",
        de: "GitHub öffnet sich mit der ausgefüllten Anfrage. Prüfe sie und klicke auf Submit. Danke!",
    },
    Own {
        key: "Copied! Open discord.gg/ST5YWwcCxb (the device-requests forum), click New Post, use the device's name as the title and paste the request (Ctrl+V). Thank you!",
        en: "The browser could not be opened. The request is copied: paste it (Ctrl+V) into a new issue on the project's GitHub page. Thank you!",
        de: "Der Browser konnte nicht geöffnet werden. Die Anfrage ist kopiert: Füge sie (Strg+V) in ein neues Issue auf der GitHub-Seite des Projekts ein. Danke!",
    },
    Own {
        key: "The full report (with every device BatteryHub sees) is copied. Paste it on Discord if we ask for more details.",
        en: "The full report (with every device Wireless Battery Monitor sees) is copied. Paste it into the GitHub issue if you are asked for more details.",
        de: "Der vollständige Bericht (mit allen Geräten, die Wireless Battery Monitor sieht) ist kopiert. Füge ihn ins GitHub-Issue ein, wenn du nach mehr Details gefragt wirst.",
    },
    Own {
        key: "Every unofficial add-on was not tested by the creators of BatteryHub and may contain malicious software. It talks to BatteryHub through a pipe: it is a program of its own. Only the official add-ons are loaded straight into BatteryHub's process, to use less of your PC. If you would like your add-on to become an official one, ask for it on Discord.",
        en: "Unofficial add-ons were not tested by the makers of Wireless Battery Monitor and may contain malicious software. Such an add-on talks to Wireless Battery Monitor through a pipe: it is a program of its own. Only the official add-ons are loaded straight into its process, to use less of your PC.",
        de: "Inoffizielle Add-ons wurden von den Machern von Wireless Battery Monitor nicht getestet und können Schadsoftware enthalten. Ein solches Add-on spricht über eine Pipe mit Wireless Battery Monitor: Es ist ein eigenes Programm. Nur die offiziellen Add-ons werden direkt in dessen Prozess geladen, um deinen PC weniger zu belasten.",
    },
    // BatteryHub's "is free" notice and tip page: here the credit to BatteryHub.
    Own {
        key: "BatteryHub is free and will stay free",
        en: "Based on BatteryHub by ferloom...",
        de: "Basiert auf BatteryHub von ferloom...",
    },
    Own { key: "BatteryHub is free", en: "About Wireless Battery Monitor", de: "Über Wireless Battery Monitor" },
    Own {
        key: "BatteryHub is free and will always stay free.\n\nNobody should ever pay for it. If you paid someone for BatteryHub, you were scammed: ask them for a refund.\n\nThe only official place to get it is the GitHub page: github.com/ferloom/Wireless-Device-Battery-Monitor\n\nMade with love by ferloom.",
        en: "Wireless Battery Monitor {version}, based on BatteryHub {upstream}.\n\nBatteryHub is made by ferloom and its contributors, after the original BatteryHub by krisgfx9. Device support and most of this program come from them. Thank you!\n\nFree software under the GPL-3.0 license, without any warranty.\n\nOpen BatteryHub's page on GitHub?",
        de: "Wireless Battery Monitor {version}, basiert auf BatteryHub {upstream}.\n\nBatteryHub stammt von ferloom und Mitwirkenden, nach dem ursprünglichen BatteryHub von krisgfx9. Die Geräteunterstützung und der größte Teil dieses Programms kommen von dort. Danke!\n\nFreie Software unter der Lizenz GPL-3.0, ohne jede Gewährleistung.\n\nBatteryHubs Seite auf GitHub öffnen?",
    },
];

/// A text of the program as it is shown here: `english` is the text in the sources, `translated` its
/// translation into the language `code`.
pub fn text(english: &str, translated: String, code: &str) -> String {
    if let Some(own) = OWN.iter().find(|own| own.key == english) {
        return if code.eq_ignore_ascii_case("de") { own.de } else { own.en }.to_string();
    }
    if ABOUT_BATTERYHUB.contains(&english) || !(translated.contains("BatteryHub") || translated.contains("batteryhub-taskbar.exe")) {
        return translated;
    }
    translated.replace("batteryhub-taskbar.exe", crate::install::TASKBAR.exe).replace("BatteryHub", NAME)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn shown(english: &str, translated: &str, code: &str) -> String {
        text(english, translated.to_string(), code)
    }

    #[test]
    fn the_name_replaces_batteryhub() {
        assert_eq!(shown("Open BatteryHub", "BatteryHub öffnen", "de"), "Wireless Battery Monitor öffnen");
        assert_eq!(shown("Exit", "Beenden", "de"), "Beenden");
        assert_eq!(shown("right-click batteryhub-taskbar.exe", "right-click batteryhub-taskbar.exe", "en"), "right-click wireless-battery-monitor.exe");
    }

    #[test]
    fn texts_about_batteryhub_keep_its_name() {
        let original = ABOUT_BATTERYHUB[0];
        assert_eq!(shown(original, original, "en"), original);
        let credit = "BatteryHub is free and will stay free";
        assert!(shown(credit, "BatteryHub jest darmowy", "pl").starts_with("Based on BatteryHub"));
        assert!(shown(credit, "BatteryHub ist kostenlos", "de").starts_with("Basiert auf BatteryHub"));
    }

    /// After a merge of a newer BatteryHub: a text it changed no longer matches its key here.
    #[test]
    fn every_own_text_replaces_a_text_of_the_program() {
        let english = crate::i18n::parse(crate::i18n::BUILT_IN[0].1).texts;
        for key in OWN.iter().map(|own| own.key).chain(ABOUT_BATTERYHUB.iter().copied()) {
            assert!(english.contains_key(key), "not a text of the program any more: {key}");
        }
    }

    /// No text sends people to BatteryHub's Discord, and the name is there in every language.
    #[test]
    fn no_language_mentions_discord_or_the_old_name() {
        for (code, src) in crate::i18n::BUILT_IN {
            for (english, translated) in crate::i18n::parse(src).texts {
                let shown = shown(&english, &translated, code);
                assert!(!shown.to_lowercase().contains("discord"), "lang/{code}.txt: {english}");
                let about = ABOUT_BATTERYHUB.contains(&english.as_str()) || OWN.iter().any(|own| own.key == english);
                assert!(about || !shown.to_lowercase().contains("batteryhub"), "lang/{code}.txt: {english}");
            }
        }
    }
}
