//! The version of a device state: the UTC time of its BatteryHub commit as `year.month.day.hhmm`, so a newer
//! BatteryHub always has the higher version and the same one always the same.

pub fn from_unix(seconds: i64) -> String {
    let (days, rest) = (seconds.div_euclid(86_400), seconds.rem_euclid(86_400));
    // Days to a civil date (Howard Hinnant's algorithm), counted from 1 March of year 0.
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let day_of_era = z.rem_euclid(146_097);
    let year_of_era = (day_of_era - day_of_era / 1_460 + day_of_era / 36_524 - day_of_era / 146_096) / 365;
    let day_of_year = day_of_era - (365 * year_of_era + year_of_era / 4 - year_of_era / 100);
    let month_index = (5 * day_of_year + 2) / 153;
    let day = day_of_year - (153 * month_index + 2) / 5 + 1;
    let month = if month_index < 10 { month_index + 3 } else { month_index - 9 };
    let year = year_of_era + era * 400 + i64::from(month <= 2);
    format!("{year}.{month}.{day}.{}", rest / 3_600 * 100 + rest % 3_600 / 60)
}

#[cfg(test)]
mod tests {
    use super::from_unix;

    #[test]
    fn is_the_commit_time_in_utc() {
        assert_eq!(from_unix(0), "1970.1.1.0");
        assert_eq!(from_unix(1_709_210_096), "2024.2.29.1234");
        assert_eq!(from_unix(1_767_225_599), "2025.12.31.2359");
        assert_eq!(from_unix(1_767_225_600 + 5 * 60), "2026.1.1.5");
    }
}
