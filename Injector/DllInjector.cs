using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using ETBTool.Utils;

namespace ETBTool.Injector;

public sealed class DllEntry : System.ComponentModel.INotifyPropertyChanged
{
    private double _progress;
    private string _status = "";

    public string Path { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public double Progress
    {
        get => _progress;
        set { _progress = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Progress))); }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Status
    {
        get => _status;
        set { _status = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Status))); }
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    [System.Text.Json.Serialization.JsonIgnore]
    public string FileName => string.IsNullOrWhiteSpace(Path) ? "(无效路径)" : System.IO.Path.GetFileName(Path);

    [System.Text.Json.Serialization.JsonIgnore]
    public string Folder => string.IsNullOrWhiteSpace(Path) ? "" : (System.IO.Path.GetDirectoryName(Path) ?? "");

    [System.Text.Json.Serialization.JsonIgnore]
    public string SizeText
    {
        get
        {
            try
            {
                if (!System.IO.File.Exists(Path)) return "文件缺失";
                var size = new System.IO.FileInfo(Path).Length;
                return size >= 1024 * 1024 ? $"{size / 1024.0 / 1024.0:0.##} MB" : $"{size / 1024.0:0.#} KB";
            }
            catch { return ""; }
        }
    }
}

public static class InjectorStore
{
    private static readonly string FilePath = Path.Combine(Models.GamePaths.AppConfigPath, "injector.json");

    public static List<DllEntry> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new List<DllEntry>();
            var json = File.ReadAllText(FilePath, Encoding.UTF8);
            return System.Text.Json.JsonSerializer.Deserialize<List<DllEntry>>(json) ?? new List<DllEntry>();
        }
        catch { return new List<DllEntry>(); }
    }

    public static void Save(IEnumerable<DllEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath,
                System.Text.Json.JsonSerializer.Serialize(entries, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }),
                Encoding.UTF8);
        }
        catch { }
    }

    public static List<string> GetMissing()
    {
        return Load().Where(e => !string.IsNullOrWhiteSpace(e.Path) && !File.Exists(e.Path))
                     .Select(e => e.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void RemoveMissing()
    {
        var list = Load().Where(e => !string.IsNullOrWhiteSpace(e.Path) && File.Exists(e.Path)).ToList();
        Save(list);
    }
}

public static class DllInjector
{
    public const string GameProcessName = "Backrooms-Win64-Shipping";
    public const string SteamAppId = "1943950";

    private const uint ProcessAccess = 0x0002 | 0x0008 | 0x0010 | 0x0020 | 0x0400; // VM_WRITE|VM_OP|VM_READ|VM_OPERATION|QUERY_INFORMATION
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint PageReadWrite = 0x04;
    private const uint MemRelease = 0x8000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, UIntPtr size, uint allocationType, uint protect);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr written);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string moduleName);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string procName);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(IntPtr process, IntPtr attributes, uint stackSize, IntPtr startAddress, IntPtr parameter, uint flags, out uint threadId);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint freeType);

    private static string T(string zh, string en) => LanguageManager.IsChinese ? zh : en;

    public static Process? FindGame() =>
        Process.GetProcessesByName(GameProcessName).FirstOrDefault();

    public static string? FindSteam()
    {
        // 优先读注册表中的 Steam 安装位置（含自定义安装目录）
        var candidates = new List<string>();
        foreach (var (key, valueName) in new[]
                 {
                     (@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe"),
                     (@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"),
                     (@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                     (@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath")
                 })
        {
            try
            {
                var value = Registry.GetValue(key, valueName, null) as string;
                if (string.IsNullOrWhiteSpace(value)) continue;
                value = value.Trim('"');
                candidates.Add(value);
                candidates.Add(Path.Combine(value, "steam.exe"));
            }
            catch { }
        }
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steam.exe"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam", "steam.exe"));
        candidates.Add(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "Steam", "steam.exe"));

        foreach (var candidate in candidates)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                var exe = candidate.EndsWith("steam.exe", StringComparison.OrdinalIgnoreCase) ? candidate : Path.Combine(candidate, "steam.exe");
                if (File.Exists(exe)) return exe;
            }
            catch { }
        }
        return null;
    }

    public static async Task<Process> EnsureGameAndInjectAsync(
        string dllPath, Action<string, double> progress, CancellationToken token = default)
    {
        if (!File.Exists(dllPath)) throw new FileNotFoundException(T("DLL 文件不存在", "DLL file not found"), dllPath);
        if (!Environment.Is64BitProcess) throw new PlatformNotSupportedException(T("需要 64 位版本的 ETBTool", "A 64-bit build of ETBTool is required"));

        var game = FindGame();
        if (game == null)
        {
            progress(T("正在检测 Steam...", "Checking Steam..."), 5);
            var steamRunning = Process.GetProcessesByName("steam").FirstOrDefault() != null;
            if (!steamRunning)
            {
                var steam = FindSteam() ?? throw new InvalidOperationException(T("未找到 Steam，请先安装并登录 Steam", "Steam was not found. Please install and sign in to Steam."));
                progress(T("正在启动 Steam...", "Starting Steam..."), 12);
                Process.Start(new ProcessStartInfo(steam) { UseShellExecute = true });
                var deadline = DateTime.UtcNow.AddSeconds(60);
                while (DateTime.UtcNow < deadline && Process.GetProcessesByName("steam").Length == 0)
                {
                    token.ThrowIfCancellationRequested();
                    await Task.Delay(1000, token);
                }
            }
            progress(T("正在通过 Steam 启动游戏...", "Launching the game via Steam..."), 25);
            Process.Start(new ProcessStartInfo($"steam://rungameid/{SteamAppId}") { UseShellExecute = true });

            var wait = DateTime.UtcNow.AddMinutes(4);
            while (DateTime.UtcNow < wait)
            {
                token.ThrowIfCancellationRequested();
                game = FindGame();
                if (game != null) break;
                await Task.Delay(1500, token);
            }
            if (game == null) throw new TimeoutException(T("等待游戏启动超时，请确认游戏已安装并登录 Steam", "Timed out waiting for the game. Make sure it is installed and Steam is signed in."));
        }

        progress(T("游戏已启动，正在注入 DLL...", "Game started, injecting DLL..."), 75);
        Inject((uint)game.Id, dllPath);
        progress(T("注入成功", "Injected successfully"), 100);
        return game;
    }

    public static void Inject(uint processId, string dllPath)
    {
        if (!File.Exists(dllPath)) throw new FileNotFoundException(T("DLL 文件不存在", "DLL file not found"), dllPath);
        var process = OpenProcess(ProcessAccess, false, (int)processId);
        if (process == IntPtr.Zero) throw new InvalidOperationException(T("无法打开游戏进程，请以管理员身份运行 ETBTool", "Could not open the game process. Please run ETBTool as administrator."));

        IntPtr remote = IntPtr.Zero;
        IntPtr thread = IntPtr.Zero;
        try
        {
            var bytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remote = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)bytes.Length, MemCommit | MemReserve, PageReadWrite);
            if (remote == IntPtr.Zero) throw new InvalidOperationException("远程内存分配失败");

            if (!WriteProcessMemory(process, remote, bytes, (UIntPtr)bytes.Length, out _))
                throw new InvalidOperationException($"写入 DLL 路径失败（错误码 {Marshal.GetLastWin32Error()}）");

            var kernel32 = GetModuleHandle("kernel32.dll");
            var loadLibrary = GetProcAddress(kernel32, "LoadLibraryW");
            if (loadLibrary == IntPtr.Zero) throw new InvalidOperationException("无法获取 LoadLibraryW 地址");

            thread = CreateRemoteThread(process, IntPtr.Zero, 0, loadLibrary, remote, 0, out _);
            if (thread == IntPtr.Zero) throw new InvalidOperationException($"创建注入线程失败（错误码 {Marshal.GetLastWin32Error()}）");
            if (WaitForSingleObject(thread, 15000) == 0xFFFFFFFF)
                throw new TimeoutException("等待注入线程超时");
        }
        finally
        {
            if (thread != IntPtr.Zero) CloseHandle(thread);
            if (remote != IntPtr.Zero) VirtualFreeEx(process, remote, UIntPtr.Zero, MemRelease);
            CloseHandle(process);
        }
    }
}
