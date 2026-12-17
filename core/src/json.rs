use crate::schedule::{BAD_BLOCK, BAD_DURATION, BAD_WEIGHT, MAX_SAFE};
use crate::{Mode, Plan};
use serde_json::{Map, Value, json};

type Fields = Map<String, Value>;
type Result<T> = std::result::Result<T, &'static str>;

pub(crate) fn error(message: &str) -> String {
    json!({ "error": message }).to_string()
}

pub(crate) fn compute(input: &[u8]) -> String {
    match parse(input).and_then(Plan::schedule) {
        Ok(plan) => serde_json::to_string(&plan).unwrap_or_else(|_| error("排程结果编码失败")),
        Err(message) => error(message),
    }
}

fn parse(input: &[u8]) -> Result<Plan> {
    if input.len() > 1024 * 1024 {
        return Err("排程参数过长");
    }
    let data: Fields =
        serde_json::from_slice(input).map_err(|_| "排程参数需为有效的 UTF-8 JSON 对象")?;
    let day = flag(&data, "day")?;
    let mode = if day {
        let periods = data.get("periods").ok_or("请至少安排一个工作时段")?;
        Mode::Day {
            periods: ranges(periods, true)?,
        }
    } else {
        let start = match data.get("start") {
            None => 11 * 60 + 30,
            Some(value) => clock(value, false).ok_or("请输入有效的开始时间")?,
        };
        let total = duration(&data, "total", 120)?;
        let blocks = match data.get("blocks") {
            None => vec![(720, 780), (1080, 1140)],
            Some(value) => ranges(value, false)?,
        };
        Mode::Continuous {
            start,
            total,
            blocks,
            fixed: flag(&data, "fixed")?,
        }
    };
    let weights = match data.get("weights") {
        None => Vec::new(),
        Some(value) => value
            .as_array()
            .ok_or(BAD_WEIGHT)?
            .iter()
            .map(|v| v.as_f64().ok_or(BAD_WEIGHT))
            .collect::<Result<_>>()?,
    };
    Ok(Plan {
        mode,
        every: duration(&data, "every", if day { 30 } else { 25 })?,
        rest: duration(&data, "rest", 5)?,
        weights,
    })
}

fn flag(data: &Fields, name: &str) -> Result<bool> {
    match data.get(name) {
        None => Ok(false),
        Some(value) => value.as_bool().ok_or("排程模式需要布尔值"),
    }
}

fn duration(data: &Fields, name: &str, default: u64) -> Result<u64> {
    let Some(value) = data.get(name) else {
        return Ok(default);
    };
    let n = match value {
        Value::String(s) if s.trim().bytes().all(|x| x.is_ascii_digit()) => {
            s.trim().parse::<u64>().map_err(|_| BAD_DURATION)?
        }
        Value::Number(num) => {
            let x = num.as_f64().ok_or(BAD_DURATION)?;
            if x.fract() != 0.0 || x < 0.0 {
                return Err(BAD_DURATION);
            }
            x as u64
        }
        _ => return Err(BAD_DURATION),
    };
    if n <= MAX_SAFE {
        Ok(n)
    } else {
        Err(BAD_DURATION)
    }
}

fn ranges(value: &Value, day: bool) -> Result<Vec<(u16, u16)>> {
    let (bad, missing, invalid) = if day {
        (
            "请至少安排一个工作时段",
            "请补全工作时段",
            "请输入有效的起止时间",
        )
    } else {
        ("请检查禁排时段", "请补全禁排时段", BAD_BLOCK)
    };
    value
        .as_array()
        .ok_or(bad)?
        .iter()
        .map(|pair| {
            let [a, b] = pair.as_array().ok_or(missing)?.as_slice() else {
                return Err(missing);
            };
            Ok((
                clock(a, false).ok_or(invalid)?,
                clock(b, true).ok_or(invalid)?,
            ))
        })
        .collect()
}

fn clock(value: &Value, allow_end: bool) -> Option<u16> {
    let s = value.as_str()?;
    if allow_end && s == "24:00" {
        return Some(1440);
    }
    let (hours, minutes) = s.split_once(':')?;
    if !(1..=2).contains(&hours.len())
        || minutes.len() != 2
        || !hours
            .bytes()
            .chain(minutes.bytes())
            .all(|b| b.is_ascii_digit())
    {
        return None;
    }
    let hour = hours.parse::<u16>().ok()?;
    let minute = minutes.parse::<u16>().ok()?;
    (hour < 24 && minute < 60).then_some(hour * 60 + minute)
}
