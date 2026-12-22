//! The device families BatteryHub supports, from the table in its README: what the app's compatibility
//! search looks through. Used by build.rs (which writes them into the program) and by the tests.
use serde::Serialize;

#[derive(Debug, PartialEq, Eq, Serialize)]
pub struct Family {
    pub name: String,
    /// Models, USB ids and remarks as plain text.
    pub notes: String,
}

/// Every row of the tables between "## Supported devices" and the next "## " heading.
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
    (!is_header && !notes.is_empty()).then_some(Family { name, notes })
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
        | Logitech | HID++ over **LIGHTSPEED** |\n| Razer X | Dongle `1532:0550` ([docs](https://a.b/c), MIT) |\n\
        | Solakaka | SM809 (`04F3:026F`) | pushes |\ntext\n## Unsupported devices\n| No | way |\n";

    #[test]
    fn reads_the_supported_table_only() {
        let family = |name: &str, notes: &str| Family { name: name.into(), notes: notes.into() };
        assert_eq!(
            parse(README),
            [
                family("Logitech", "HID++ over LIGHTSPEED"),
                family("Razer X", "Dongle 1532:0550 (docs, MIT)"),
                family("Solakaka", "SM809 (04F3:026F) · pushes")
            ]
        );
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
