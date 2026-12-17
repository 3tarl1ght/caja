//! Caja 的离线排程核心。时间均为从首日零点起算的分钟。

mod json;
mod schedule;

pub use schedule::{Mode, Plan, Schedule, Segment, SegmentKind};

use std::ffi::{CStr, CString, c_char};
use std::panic::catch_unwind;

#[unsafe(no_mangle)]
pub extern "C" fn caja_abi_version() -> u32 {
    1
}

/// # Safety
///
/// input 须为空指针或指向本次调用期间有效、以 NUL 结束且不可变的字节串。
/// 返回值由核心分配，调用方只能读取并在用完后交给 caja_free 一次。
#[unsafe(no_mangle)]
pub unsafe extern "C" fn caja_schedule(input: *const c_char) -> *const c_char {
    let response = catch_unwind(|| {
        if input.is_null() {
            return json::error("缺少排程参数");
        }
        // SAFETY: 调用方保证非空指针指向有效的 NUL 结尾字节串。
        let bytes = unsafe { CStr::from_ptr(input) }.to_bytes();
        json::compute(bytes)
    })
    .unwrap_or_else(|_| json::error("排程计算异常"));
    // JSON 编码会转义字符串中的控制字符，结果不含内部 NUL。
    CString::new(response).unwrap_or_default().into_raw()
}

/// # Safety
///
/// result 须为空指针或尚未释放、未被修改的 caja_schedule 返回值。
#[unsafe(no_mangle)]
pub unsafe extern "C" fn caja_free(result: *mut c_char) {
    if !result.is_null() {
        // SAFETY: 调用方按约定移交原始指针的唯一所有权。
        drop(unsafe { CString::from_raw(result) });
    }
}
