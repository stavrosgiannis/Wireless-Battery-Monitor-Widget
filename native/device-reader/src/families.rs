//! The device families BatteryHub supports, from the table in its README: what the app's compatibility
//! search looks through. Used by build.rs (which writes them into the program) and by the tests.
use serde::Serialize;

use crate::skipped::SWITCHED_FOR_A_READ;

#[derive(Debug, PartialEq, Eq, Serialize)]
pub struct Family {
    pub name: String,
    /// Models, USB ids and remarks as plain text.
    pub notes: String,
}

/// Every row of the tables between "## Supported devices" and the next "## " heading, with a remark on the
/// receivers this app leaves out.
pub fn parse(readme: &str) -> Vec<Family> {
    readme
        .lines()
        .skip_while(|line| line.trim_end() != "## Supported devices")
        .skip(1)
        .take_while(|line| !line.starts_with("## "))
        .filter_map(row)
        .collect()
}

fn row(line: &str) -> Option<Family> {
    let cells = line.trim().strip_prefix('|')?.strip_suffix('|')?;
    let mut cells = cells.split('|').map(plain);
    let name = cells.next()?;
    let notes = cells.filter(|c| !c.is_empty()).collect::<Vec<_>>().join(" · ");
    let is_header = name == "Family" || name.chars().all(|c| matches!(c, '-' | ':' | ' '));
    (!is_header && !notes.is_empty()).then(|| Family { notes: with_remark(notes), name })
}

fn with_remark(notes: String) -> String {
    let skipped: Vec<String> = SWITCHED_FOR_A_READ
        .iter()
        .map(|(vid, pid)| format!("{vid:04X}:{pid:04X}"))
        .filter(|id| notes.contains(id.as_str()))
        .collect();
    if skipped.is_empty() { notes } else { format!("Not read by this app: {}. {notes}", skipped.join(", ")) }
}

/// Markdown without its markup: links become their text, code and bold marks go.
fn plain(cell: &str) -> String {
    let mut out = String::with_capacity(cell.len());
    let mut rest = cell.trim();
    while let Some(open) = rest.find('[') {
        let link = rest[open..].find("](").and_then(|mid| {
            let end = rest[open + mid..].find(')')?;
            Some((&rest[open + 1..open + mid], open + mid + end + 1))
        });
        let Some((text, end)) = link else { break };
        out.push_str(&rest[..open]);
        out.push_str(text);
        rest = &rest[end..];
    }
    out.push_str(rest);
    out.replace(['`', '*'], "")
}

#[cfg(test)]
mod tests {
    use super::*;

    const README: &str = "# X\n| Not | this |\n## Supported devices\n\n| Family | Notes |\n|---|---|\n\
        | Logitech | HID++ over **LIGHTSPEED** |\n| Razer X | Dongle `1532:0099` ([docs](https://a.b/c), MIT) |\n\
        | Solakaka | SM809 (`04F3:026F`) | pushes |\ntext\n## Unsupported devices\n| No | way |\n";

    #[test]
    fn reads_the_supported_table_only() {
        let family = |name: &str, notes: &str| Family { name: name.into(), notes: notes.into() };
        assert_eq!(
            parse(README),
            [
                family("Logitech", "HID++ over LIGHTSPEED"),
                family("Razer X", "Dongle 1532:0099 (docs, MIT)"),
                family("Solakaka", "SM809 (04F3:026F) · pushes")
            ]
        );
    }

    #[test]
    fn says_which_receivers_this_app_leaves_out() {
        let families = parse("## Supported devices\n| Headset | `1532:0550` or `1532:0099` |\n");
        assert_eq!(families[0].notes, "Not read by this app: 1532:0550. 1532:0550 or 1532:0099");
    }

    #[test]
    fn finds_the_families_of_the_pinned_batteryhub() {
        let readme =
            std::fs::read_to_string(concat!(env!("CARGO_MANIFEST_DIR"), "/../../external/BatteryHub/README.md"))
                .unwrap();
        let families = parse(&readme);
        assert!(families.len() > 200, "{} families", families.len());
        for brand in ["Logitech", "SteelSeries", "Razer"] {
            assert!(families.iter().any(|f| f.name == brand), "{brand}");
        }
    }
}
