use caja_core::{Mode, Plan, SegmentKind, caja_abi_version, caja_free, caja_schedule};
use serde_json::{Value, json};
use std::ffi::{CStr, CString};

fn raw_call(bytes: &[u8]) -> Value {
    let input = CString::new(bytes).unwrap();
    // SAFETY: 保持输入在调用期间有效，输出立即复制后释放。
    unsafe {
        let ptr = caja_schedule(input.as_ptr());
        assert!(!ptr.is_null());
        let bytes = CStr::from_ptr(ptr).to_bytes().to_vec();
        caja_free(ptr.cast_mut());
        serde_json::from_slice(&bytes).unwrap()
    }
}

fn call(input: Value) -> Value {
    raw_call(&serde_json::to_vec(&input).unwrap())
}

#[test]
fn continuous_lunch_covers_a_break() {
    let output = call(json!({
        "start":"11:30", "total":120, "every":30, "rest":5, "blocks":[["12:00","13:00"]],
        "periods":[["09:00","11:30"],["13:30","17:00"]], "day":false, "weights":[60,40]
    }));
    assert_eq!(
        output,
        json!({
            "start":690, "end":870, "focus":110, "rest":10, "skip":60, "gap":0, "minutes":[66,44],
            "segments":[
                {"type":"work", "start":690, "end":720},
                {"type":"skip", "start":720, "end":780},
                {"type":"work", "start":780, "end":810},
                {"type":"break", "start":810, "end":815},
                {"type":"work", "start":815, "end":845},
                {"type":"break", "start":845, "end":850},
                {"type":"work", "start":850, "end":870}
            ]
        })
    );
}

#[test]
fn day_sorts_periods_and_observes_gaps_without_skipping_lunch_twice() {
    let output = call(json!({
        "day":true, "periods":[["13:30","17:00"],["9:00","11:30"]], "weights":[60,40],
        "blocks":[["00:00","24:00"]]
    }));
    assert_eq!(output["start"], 540);
    assert_eq!(output["end"], 1020);
    assert_eq!(output["focus"], 315);
    assert_eq!(output["rest"], 45);
    assert_eq!(output["gap"], 120);
    assert_eq!(output["skip"], 0);
    assert_eq!(output["minutes"], json!([189, 126]));
    assert_eq!(
        output["segments"][9],
        json!({"type":"gap","start":690,"end":810})
    );
}

#[test]
fn adjacent_periods_start_new_cycles() {
    let output = call(json!({"day":true, "periods":[["23:00","23:30"],["23:30","24:00"]]}));
    assert_eq!(output["focus"], 60);
    assert_eq!(output["end"], 1440);
    assert_eq!(output["segments"].as_array().unwrap().len(), 2);
}

#[test]
fn merges_midnight_and_overlapping_blocks() {
    let output = call(json!({
        "start":"23:25", "total":60, "every":30, "rest":8,
        "blocks":[["23:55","00:02"], ["00:01","00:06"], ["00:06","00:08"]]
    }));
    assert_eq!(output["focus"], 60);
    assert_eq!(output["skip"], 13);
    assert_eq!(
        output["segments"][1],
        json!({"type":"skip","start":1435,"end":1448})
    );
    assert_eq!(output["end"], 1478);
}

#[test]
fn interrupted_break_resumes_only_the_uncovered_part() {
    let output = call(json!({
        "start":"9:00", "total":46, "every":30, "rest":10, "blocks":[["09:34","09:36"]]
    }));
    assert_eq!(output["rest"], 8);
    assert_eq!(output["focus"], 38);
    assert_eq!(output["end"], 588);
    assert_eq!(
        output["segments"][3],
        json!({"type":"break","start":576,"end":580})
    );
}

#[test]
fn no_trailing_break_and_optional_breaks() {
    let output = call(json!({"start":"09:00","total":" 35 ","every":30,"rest":5}));
    assert_eq!(output["focus"], 35);
    assert_eq!(output["rest"], 0);
    assert_eq!(output["minutes"], json!([]));
    let no_breaks = call(json!({"start":"00:00","total":1440,"rest":0,"blocks":[]}));
    assert_eq!(
        no_breaks["segments"],
        json!([{"type":"work","start":0,"end":1440}])
    );
}

#[test]
fn fixed_duration_includes_blocked_time() {
    let output = call(json!({"start":"11:45","total":30,"every":30,"fixed":true}));
    assert_eq!(output["skip"], 15);
    assert_eq!(output["focus"], 15);
    assert_eq!(output["end"], 735);
}

#[test]
fn allocation_rounds_in_order_and_preserves_minimum() {
    for (weights, expected) in [
        (json!([1, 1]), json!([3, 2])),
        (json!([999, 1, 1]), json!([3, 1, 1])),
        (json!([0.2, 0.4, 0.4]), json!([1, 2, 2])),
        (json!([1, 1, 1, 1, 1]), json!([1, 1, 1, 1, 1])),
    ] {
        assert_eq!(
            call(json!({"total":5,"weights":weights}))["minutes"],
            expected
        );
    }
}

#[test]
fn rejects_invalid_clock_ranges_duration_weights_and_runaway_plans() {
    for input in [
        json!({"start":"24:00"}),
        json!({"start":"9:2"}),
        json!({"start":"+1:30"}),
        json!({"total":0}),
        json!({"every":0}),
        json!({"every":1.1}),
        json!({"rest":-1}),
        json!({"total":9_007_199_254_740_992_u64}),
        json!({"rest":null}),
        json!({"blocks":[["1:00","01:00"]]}),
        json!({"blocks":[["0:00","24:00"]]}),
        json!({"blocks":[["12:00"]]}),
        json!({"blocks":{}}),
        json!({"start":"12:15","total":5,"fixed":true}),
        json!({"total":1_000_000,"every":1,"rest":1}),
        json!({"day":"false"}),
        json!({"day":true,"periods":[]}),
        json!({"day":true,"periods":[["13:00","12:00"]]}),
        json!({"day":true,"periods":[["9:00","10:00"],["9:30","10:30"]]}),
        json!({"weights":[0,1]}),
        json!({"weights":[-1]}),
        json!({"weights":[null]}),
        json!({"total":1,"weights":[2,3]}),
    ] {
        let result = call(input.clone());
        assert!(result["error"].is_string(), "{input}: {result}");
    }
}

#[test]
fn invalid_c_input_returns_owned_utf8_errors() {
    assert_eq!(caja_abi_version(), 1);
    // SAFETY: ABI 文档允许传 NULL，输出只释放一次。
    unsafe {
        let ptr = caja_schedule(std::ptr::null());
        assert!(!ptr.is_null());
        assert_eq!(
            CStr::from_ptr(ptr).to_str().unwrap(),
            r#"{"error":"缺少排程参数"}"#
        );
        caja_free(ptr.cast_mut());
        caja_free(std::ptr::null_mut());
    }
    for bytes in [b"[]".as_slice(), b"", b"{", b"\xFF\xFE"] {
        assert!(raw_call(bytes)["error"].is_string());
    }
    assert!(raw_call(&vec![b' '; 1024 * 1024 + 1])["error"].is_string());
}

#[test]
fn every_segment_and_minute_is_accounted_for() {
    for start in (0..1440).step_by(47) {
        for total in [10, 31, 70, 120, 240, 1440, 2750] {
            for rest in [0, 5, 15, 90] {
                let result = Plan {
                    mode: Mode::Continuous {
                        start,
                        total,
                        blocks: vec![(710, 780), (1400, 45), (721, 800)],
                        fixed: false,
                    },
                    every: 25,
                    rest,
                    weights: vec![12.0, 21.0, 7.0],
                }
                .schedule()
                .unwrap();
                assert_eq!(result.focus + result.rest, total);
                assert_eq!(result.end - result.start, total + result.skip);
                assert_eq!(result.minutes.iter().sum::<u64>(), result.focus);
                assert!(result.minutes.iter().all(|n| *n >= 1));
                let mut now = result.start;
                for segment in result.segments {
                    assert_eq!(segment.start, now);
                    assert!(segment.end > segment.start);
                    for m in segment.start..segment.end {
                        let t = m % 1440;
                        let blocked = (710..800).contains(&t) || !(45..1400).contains(&t);
                        assert_eq!(segment.kind == SegmentKind::Skip, blocked);
                    }
                    now = segment.end;
                }
                assert_eq!(now, result.end);
            }
        }
    }
}

#[test]
fn calls_are_thread_safe() {
    std::thread::scope(|s| {
        for total in 5..13 {
            s.spawn(move || {
                for _ in 0..60 {
                    assert_eq!(call(json!({"total":total}))["focus"], total);
                }
            });
        }
    });
}
