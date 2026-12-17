$ErrorActionPreference = 'Stop'
$dll = (Get-Item -LiteralPath "$PSScriptRoot\..\artifacts\win-x64\caja_core.dll").FullName
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class CajaNativeTest {
    [DllImport(@"$dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern uint caja_abi_version();
    [DllImport(@"$dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr caja_schedule(byte[] input);
    [DllImport(@"$dll", CallingConvention = CallingConvention.Cdecl)]
    public static extern void caja_free(IntPtr output);
}
"@
if ([CajaNativeTest]::caja_abi_version() -ne 1) { throw 'Unexpected ABI version.' }
$payload = '{"start":"11:30","total":120,"every":30,"rest":5,"blocks":[["12:00","13:00"]],"weights":[60,40]}'
$bytes = [Text.Encoding]::UTF8.GetBytes($payload + [char]0)
$result = [CajaNativeTest]::caja_schedule($bytes)
if ($result -eq [IntPtr]::Zero) { throw 'Expected schedule result.' }
try {
    # The success payload contains ASCII keys and numeric values only.
    $plan = [Runtime.InteropServices.Marshal]::PtrToStringAnsi($result) | ConvertFrom-Json
    if ($plan.focus -ne 110 -or $plan.end -ne 870 -or ($plan.minutes -join ',') -ne '66,44') {
        throw 'Unexpected plan or allocation.'
    }
}
finally { [CajaNativeTest]::caja_free($result) }
Write-Host 'Native DLL smoke test passed (ABI 1).'
