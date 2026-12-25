# ctrlc.ps1 - Ctrl-C (Ctrl-Break, which danlang takes as the same and Windows lets a program send) to tests/grid/ctrlc.dl,
# one a second, and what it should have shown: pwsh tests/grid/ctrlc.ps1 [danlang.exe]
param([string]$Exe = "$PSScriptRoot/../../bin/Debug/net8.0/danlang.exe")
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class Group {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Start { public int cb; public string a, desktop, title; public int x, y, w, h, cw, ch, fill, flags; public short show, c2; public IntPtr r2, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct Proc { public IntPtr process, thread; public int pid, tid; }
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcess(string app, StringBuilder line, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref Start s, out Proc p);
    [DllImport("kernel32", SetLastError = true)] public static extern bool GenerateConsoleCtrlEvent(uint ev, uint group);
    public static int Run(string line, IntPtr to) { var s = new Start(); s.cb = Marshal.SizeOf<Start>(); s.flags = 0x100; s.o = s.e = to; if (!CreateProcess(null, new StringBuilder(line), IntPtr.Zero, IntPtr.Zero, true, 0x200, IntPtr.Zero, null, ref s, out var p)) throw new System.ComponentModel.Win32Exception(); return p.pid; }
}
'@
$out = [IO.Path]::GetTempFileName()
function Read-Shown { $f = [IO.FileStream]::new($out, 'Open', 'Read', [IO.FileShare]::ReadWrite); $r = [IO.StreamReader]::new($f); $r.ReadToEnd() -replace "`r", ''; $r.Dispose() }
$file = [IO.FileStream]::new($out, 'Create', 'Write', [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Inheritable)
$id = [Group]::Run("`"$((Resolve-Path $Exe).Path)`" `"$PSScriptRoot\ctrlc.dl`"", $file.SafeFileHandle.DangerousGetHandle())
for ($i = 0; $i -lt 100 -and (Read-Shown) -eq ''; $i++) { Start-Sleep -Milliseconds 200 }     # (its library loaded)
for ($i = 0; $i -lt 10 -and (Get-Process -Id $id -ErrorAction SilentlyContinue); $i++) { Start-Sleep 1; [void][Group]::GenerateConsoleCtrlEvent(1, $id) }
if (Get-Process -Id $id -ErrorAction SilentlyContinue) { Stop-Process -Id $id -Force; Start-Sleep 1 }
$file.Dispose()
$got = Read-Shown; Remove-Item $out -ErrorAction SilentlyContinue
$want = @('caught starts', '{"caught" {"interrupted" :intr}}', 'timed starts', '{"timed" {"interrupted" :intr}}', 'nested starts', '{"nested" {"interrupted" :intr}}', '3', 'program starts', '{"program" 2}') -join "`n"
if ($got.StartsWith($want)) { 'ctrlc: as it should be' } else { "ctrlc: FAIL`n$got"; exit 1 }
