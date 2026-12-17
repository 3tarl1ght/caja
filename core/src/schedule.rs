use serde::Serialize;

const DAY: usize = 1440;
const MAX_STEPS: usize = 20_000;
pub(crate) const MAX_SAFE: u64 = (1 << 53) - 1;
pub(crate) const BAD_DURATION: &str = "总时长和专注时长需为正整数，休息时长可为 0";
pub(crate) const BAD_BLOCK: &str = "禁排时段需要两个不同的有效时间";
pub(crate) const BAD_WEIGHT: &str = "任务权重必须为有效正数";
const TOO_LONG: &str = "计划太长或分段过多，请缩短总时长";

#[derive(Debug)]
pub enum Mode {
    Continuous {
        start: u16,
        total: u64,
        blocks: Vec<(u16, u16)>,
        fixed: bool,
    },
    Day {
        periods: Vec<(u16, u16)>,
    },
}

#[derive(Debug)]
pub struct Plan {
    pub mode: Mode,
    pub every: u64,
    pub rest: u64,
    pub weights: Vec<f64>,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum SegmentKind {
    Work,
    Break,
    Skip,
    Gap,
}

#[derive(Debug, PartialEq, Eq, Serialize)]
pub struct Segment {
    #[serde(rename = "type")]
    pub kind: SegmentKind,
    pub start: u64,
    pub end: u64,
}

#[derive(Debug, Default, PartialEq, Eq, Serialize)]
pub struct Schedule {
    pub start: u64,
    pub end: u64,
    pub focus: u64,
    pub rest: u64,
    pub skip: u64,
    pub gap: u64,
    pub segments: Vec<Segment>,
    pub minutes: Vec<u64>,
}

impl Plan {
    pub fn schedule(self) -> Result<Schedule, &'static str> {
        let Self {
            mode,
            every,
            rest,
            weights,
        } = self;
        if !(1..=MAX_SAFE).contains(&every) || rest > MAX_SAFE {
            return Err(BAD_DURATION);
        }
        let mut result = match mode {
            Mode::Continuous {
                start,
                total,
                blocks,
                fixed,
            } => continuous(start, total, every, rest, &blocks, fixed)?,
            Mode::Day { mut periods } => {
                periods.sort_unstable();
                let first = periods.first().ok_or("请至少安排一个工作时段")?;
                let mut day = Schedule::at(first.0);
                for (from, to) in periods {
                    if from >= to || to as usize > DAY {
                        return Err("结束时间应晚于开始时间，且在同一天内");
                    }
                    if u64::from(from) < day.end {
                        return Err("工作时段不能重叠，请调整起止时间");
                    }
                    if u64::from(from) > day.end {
                        day.append(SegmentKind::Gap, u64::from(from) - day.end);
                    }
                    // 每段从新的专注周期开始。相邻时段也保留用户给定的分界。
                    let part = continuous(from, u64::from(to - from), every, rest, &[], false)?;
                    day.focus += part.focus;
                    day.rest += part.rest;
                    day.segments.extend(part.segments);
                    day.end = part.end;
                }
                day
            }
        };
        result.minutes = allocate(result.focus, &weights)?;
        Ok(result)
    }
}

impl Schedule {
    fn at(start: u16) -> Self {
        Self {
            start: start.into(),
            end: start.into(),
            ..Self::default()
        }
    }

    fn append(&mut self, kind: SegmentKind, duration: u64) {
        debug_assert!(duration > 0);
        let start = self.end;
        self.end += duration;
        match kind {
            SegmentKind::Work => self.focus += duration,
            SegmentKind::Break => self.rest += duration,
            SegmentKind::Skip => self.skip += duration,
            SegmentKind::Gap => self.gap += duration,
        }
        match self.segments.last_mut() {
            Some(last) if last.kind == kind => last.end = self.end,
            _ => self.segments.push(Segment {
                kind,
                start,
                end: self.end,
            }),
        }
    }
}

fn continuous(
    start: u16,
    total: u64,
    every: u64,
    rest: u64,
    blocks: &[(u16, u16)],
    fixed: bool,
) -> Result<Schedule, &'static str> {
    if start as usize >= DAY {
        return Err("请输入有效的开始时间");
    }
    if !(1..=MAX_SAFE).contains(&total) {
        return Err(BAD_DURATION);
    }
    let mut blocked = [false; DAY];
    for &(from, to) in blocks {
        let (a, b) = (from as usize, to as usize);
        if a >= DAY || b > DAY || a == b {
            return Err(BAD_BLOCK);
        }
        if a < b {
            blocked[a..b].fill(true);
        } else {
            blocked[a..].fill(true);
            blocked[..b].fill(true);
        }
    }
    let open = blocked.iter().filter(|&&b| !b).count() as u64;
    if open == 0 {
        return Err("全天都在禁排时段内，请缩短禁排时间");
    }
    // 每分钟到下一个边界的距离。多看一天，让跨午夜的禁排完整抵扣短休。
    let mut spans = [0_u16; DAY];
    let mut run = 0;
    for i in (0..DAY * 2).rev() {
        let m = i % DAY;
        run = if blocked[m] == blocked[(m + 1) % DAY] {
            run + 1
        } else {
            1
        };
        spans[m] = run;
    }
    let mut out = Schedule::at(start);
    let limit = out.start + total;
    if limit > MAX_SAFE {
        return Err(TOO_LONG);
    }
    let mut left = total;
    if fixed {
        left = total / DAY as u64 * open;
        for i in 0..(total % DAY as u64) as usize {
            left += u64::from(!blocked[(start as usize + i) % DAY]);
        }
        if left == 0 {
            return Err("所选时间全部被占用，请调整开始时间或允许顺延");
        }
    }
    let (mut worked, mut pending, mut steps) = (0_u64, 0_u64, 0);
    while if fixed { out.end < limit } else { left > 0 } {
        steps += 1;
        if steps > MAX_STEPS || out.end + left > MAX_SAFE {
            return Err(TOO_LONG);
        }
        let m = (out.end % DAY as u64) as usize;
        let mut span = u64::from(spans[m]);
        if fixed {
            span = span.min(limit - out.end);
        }
        if blocked[m] {
            if span >= rest {
                worked = 0;
            }
            pending = pending.saturating_sub(span);
            out.append(SegmentKind::Skip, span);
        } else if pending > 0 {
            let n = pending.min(span);
            pending -= n;
            left -= n;
            out.append(SegmentKind::Break, n);
        } else {
            let n = span
                .min(left)
                .min(if rest > 0 { every - worked } else { left });
            worked += n;
            left -= n;
            out.append(SegmentKind::Work, n);
            if worked >= every {
                worked = 0;
                // 短休后至少还有 1 分钟工作，否则将尾数留给最后一段专注。
                if left > rest {
                    pending = rest;
                }
            }
        }
    }
    Ok(out)
}

fn allocate(focus: u64, weights: &[f64]) -> Result<Vec<u64>, &'static str> {
    if weights.is_empty() {
        return Ok(Vec::new());
    }
    if weights
        .iter()
        .any(|w| !w.is_finite() || *w <= 0.0 || *w > MAX_SAFE as f64)
    {
        return Err(BAD_WEIGHT);
    }
    if focus < weights.len() as u64 {
        return Err("专注时长不足，请给每项待办至少保留 1 分钟");
    }
    // 与交互原型一致，按顺序就近取整，并为后续每项预留 1 分钟。最后一项收余量。
    let sum: f64 = weights.iter().sum();
    let mut left = focus;
    let mut minutes = Vec::with_capacity(weights.len());
    for (i, &weight) in weights[..weights.len() - 1].iter().enumerate() {
        let reserve = (weights.len() - i - 1) as u64;
        let rounded = (focus as f64 * weight / sum).round() as u64;
        let n = rounded.clamp(1, left - reserve);
        minutes.push(n);
        left -= n;
    }
    minutes.push(left);
    Ok(minutes)
}
