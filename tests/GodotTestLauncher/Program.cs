using System.Diagnostics;

// GdUnit4 3.2 在运行测试前会另外启动无窗口编辑器（-e/--editor 或 --import）。
// Godot 4.8 在 Windows 上完成这些步骤后退出时会访问冲突，所以只给这类调用追加
// 恢复模式；真正执行测试场景的进程沿用原参数。
var godot = Environment.GetEnvironmentVariable("GOOSE_GODOT_BIN");
if (string.IsNullOrEmpty(godot) || !File.Exists(godot) || string.Equals(Path.GetFullPath(godot),
        Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("请把 GODOT_BIN 指向 Godot .NET 可执行文件，再重新构建测试工程。");
    return 1;
}

// 逐个传递参数，保留含空格的路径与测试适配器的通信参数。
// 显式转发 stdout/stderr：适配器用它读取 Godot 版本并收集测试输出，
// 只靠子进程继承句柄时，经启动器启动会丢失这些输出。
var start = new ProcessStartInfo(godot)
{
    UseShellExecute = false,
    CreateNoWindow = true,
    RedirectStandardOutput = true,
    RedirectStandardError = true
};
foreach (var arg in args)
    start.ArgumentList.Add(arg);

var isHeadlessEditor = args.Contains("--headless") &&
    (args.Contains("-e") || args.Contains("--editor") || args.Contains("--import"));
if (OperatingSystem.IsWindows() && isHeadlessEditor && !args.Contains("--recovery-mode"))
    start.ArgumentList.Add("--recovery-mode");

using var process = Process.Start(start)!;
await Task.WhenAll(
    process.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput()),
    process.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError()),
    process.WaitForExitAsync());
return process.ExitCode;
