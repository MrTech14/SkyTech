using System.Runtime.InteropServices;
using System.Text;

namespace SkyTech.App;

internal static class Native
{
	public struct POINT
	{
		public int X;

		public int Y;
	}

	public struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	public struct MOUSEINPUT
	{
		public int dx;

		public int dy;

		public uint mouseData;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	public struct KEYBDINPUT
	{
		public ushort wVk;

		public ushort wScan;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	[StructLayout(LayoutKind.Explicit)]
	public struct INPUTUNION
	{
		[FieldOffset(0)]
		public MOUSEINPUT mi;

		[FieldOffset(0)]
		public KEYBDINPUT ki;
	}

	public struct INPUT
	{
		public uint type;

		public INPUTUNION u;
	}

	public struct MSLLHOOKSTRUCT
	{
		public POINT pt;

		public uint mouseData;

		public uint flags;

		public uint time;

		public nint dwExtraInfo;
	}

	public struct MSG
	{
		public nint hwnd;

		public uint message;

		public nint wParam;

		public nint lParam;

		public uint time;

		public POINT pt;
	}

	public delegate nint HookProc(int code, nint wParam, nint lParam);

	public static readonly nint Own = 520432;

	private const int GWL_EXSTYLE = -20;

	public const nint WS_EX_TRANSPARENT = 32;

	public const nint WS_EX_TOOLWINDOW = 128;

	public const nint WS_EX_NOACTIVATE = 134217728;

	[DllImport("user32.dll", SetLastError = true)]
	public static extern uint SendInput(uint n, INPUT[] inputs, int size);

	[DllImport("user32.dll")]
	public static extern int GetSystemMetrics(int i);

	[DllImport("user32.dll")]
	public static extern bool GetCursorPos(out POINT p);

	[DllImport("user32.dll")]
	public static extern nint GetForegroundWindow();

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	public static extern int GetClassNameW(nint h, StringBuilder b, int max);

	[DllImport("user32.dll")]
	public static extern bool SetForegroundWindow(nint h);

	[DllImport("user32.dll")]
	public static extern bool IsWindow(nint h);

	[DllImport("user32.dll")]
	public static extern bool IsIconic(nint h);

	[DllImport("user32.dll")]
	public static extern bool IsWindowVisible(nint h);

	[DllImport("user32.dll")]
	public static extern bool ShowWindow(nint h, int how);

	[DllImport("user32.dll")]
	public static extern bool BringWindowToTop(nint h);

	[DllImport("user32.dll")]
	public static extern bool AttachThreadInput(uint a, uint b, bool on);

	public delegate bool EnumProc(nint h, nint l);

	[DllImport("user32.dll")]
	public static extern bool EnumWindows(EnumProc p, nint l);

	[DllImport("dwmapi.dll")]
	public static extern int DwmGetWindowAttribute(nint h, int what, out int value, int size);

	[DllImport("kernel32.dll")]
	public static extern nint OpenProcess(uint access, bool inherit, uint pid);

	[DllImport("kernel32.dll")]
	public static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetApplicationUserModelId(nint process, ref uint length, StringBuilder id);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool OpenProcessToken(nint process, uint access, out nint token);

	[DllImport("advapi32.dll", SetLastError = true)]
	private static extern bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);

	/// <summary>Vero se il programma della finestra è aperto come amministratore. Se Windows non lascia nemmeno guardare, lo è.</summary>
	public static bool Elevated(nint h)
	{
		GetWindowThreadProcessId(h, out uint pid);
		nint process = OpenProcess(4096u, inherit: false, pid);
		if (process == 0)
		{
			return false;
		}
		try
		{
			if (!OpenProcessToken(process, 8u, out nint token))
			{
				return Marshal.GetLastWin32Error() == 5;
			}
			try
			{
				return GetTokenInformation(token, 20, out int on, 4, out _) && on != 0;
			}
			finally
			{
				CloseHandle(token);
			}
		}
		finally
		{
			CloseHandle(process);
		}
	}

	/// <summary>Identificativo dell'app a cui appartiene la finestra; vuoto se è un programma classico.</summary>
	public static string AppId(nint h)
	{
		GetWindowThreadProcessId(h, out uint pid);
		nint process = OpenProcess(4096u, inherit: false, pid);
		if (process == 0)
		{
			return "";
		}
		try
		{
			uint length = 260u;
			StringBuilder id = new StringBuilder(260);
			return (GetApplicationUserModelId(process, ref length, id) == 0) ? id.ToString() : "";
		}
		catch (System.EntryPointNotFoundException)
		{
			return "";
		}
		finally
		{
			CloseHandle(process);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct LASTINPUTINFO
	{
		public uint Size;

		public uint Time;
	}

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

	/// <summary>Da quanti secondi nessuno tocca mouse e tastiera.</summary>
	public static double IdleSeconds()
	{
		LASTINPUTINFO info = new LASTINPUTINFO { Size = 8u };
		return GetLastInputInfo(ref info) ? ((double)(uint)(System.Environment.TickCount - (int)info.Time) / 1000.0) : 0.0;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageNameW(nint process, uint flags, StringBuilder path, ref uint size);

	/// <summary>Percorso del programma che possiede la finestra, o vuoto.</summary>
	public static string ProcessPath(nint h)
	{
		GetWindowThreadProcessId(h, out uint pid);
		nint process = OpenProcess(4096u, inherit: false, pid);
		if (process == 0)
		{
			return "";
		}
		try
		{
			StringBuilder path = new StringBuilder(1024);
			uint size = 1024u;
			return QueryFullProcessImageNameW(process, 0u, path, ref size) ? path.ToString() : "";
		}
		finally
		{
			CloseHandle(process);
		}
	}

	[DllImport("user32.dll")]
	public static extern uint GetWindowThreadProcessId(nint h, out uint pid);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowTextW(nint h, StringBuilder s, int max);

	[DllImport("user32.dll")]
	public static extern nint WindowFromPoint(POINT p);

	[DllImport("user32.dll")]
	public static extern nint GetAncestor(nint h, uint flags);

	[DllImport("user32.dll")]
	public static extern short GetAsyncKeyState(int vk);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	public static extern short VkKeyScanW(char c);

	[DllImport("user32.dll")]
	public static extern bool SetWindowDisplayAffinity(nint h, uint a);

	[DllImport("user32.dll")]
	public static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
	public static extern nint GetWindowLongPtr(nint h, int i);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
	public static extern nint SetWindowLongPtr(nint h, int i, nint v);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern nint SetWindowsHookExW(int id, HookProc p, nint mod, uint thread);

	[DllImport("user32.dll")]
	public static extern bool UnhookWindowsHookEx(nint h);

	[DllImport("user32.dll")]
	public static extern nint CallNextHookEx(nint h, int code, nint w, nint l);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool RegisterHotKey(nint h, int id, uint mods, uint vk);

	[DllImport("user32.dll")]
	public static extern bool UnregisterHotKey(nint h, int id);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	public static extern nint CreateWindowExW(int ex, string cls, string name, int style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);

	[DllImport("user32.dll")]
	public static extern bool DestroyWindow(nint h);

	[DllImport("user32.dll")]
	public static extern int GetMessageW(out MSG m, nint h, uint a, uint b);

	[DllImport("user32.dll")]
	public static extern nint SetTimer(nint h, nint id, uint ms, nint proc);

	[DllImport("user32.dll")]
	public static extern bool PostThreadMessageW(uint thread, uint msg, nint w, nint l);

	[DllImport("kernel32.dll")]
	public static extern uint GetCurrentThreadId();

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	public static extern nint GetModuleHandleW(string? n);

	[DllImport("gdi32.dll")]
	public static extern bool StretchBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, int sw, int sh, uint rop);

	[DllImport("gdi32.dll")]
	public static extern int SetStretchBltMode(nint d, int m);

	[DllImport("user32.dll")]
	public static extern nint GetDC(nint h);

	[DllImport("user32.dll")]
	public static extern int ReleaseDC(nint h, nint dc);

	public static string Title(nint h)
	{
		StringBuilder stringBuilder = new StringBuilder(300);
		GetWindowTextW(h, stringBuilder, 300);
		return stringBuilder.ToString();
	}

	public static void Ex(nint h, nint add, nint remove = 0)
	{
		SetWindowLongPtr(h, -20, (GetWindowLongPtr(h, -20) | add) & ~remove);
	}

	public static bool HideFromCapture(nint h)
	{
		return SetWindowDisplayAffinity(h, 17u);
	}
}
