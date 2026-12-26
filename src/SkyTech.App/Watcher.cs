using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SkyTech.App;

public sealed class Watcher
{
	public volatile bool Armed;

	/// <summary>Con il puntatore di SkyTech la persona può muovere il mouse: a mettere in pausa è solo un suo clic.</summary>
	public volatile bool ClicksOnly;

	private readonly string _combo;

	private readonly Thread _loop;

	private uint _thread;

	private nint _win;

	private Native.HookProc? _proc;

	private nint _hook;

	private bool _escDown;

	private long _escAt;

	private Native.POINT _from;

	private long _fromAt;

	public event Action? Hotkey;

	public event Action? DoubleEsc;

	public event Action? UserMoved;

	public event Action<bool>? HotkeyReady;

	public Watcher(string combo)
	{
		_combo = combo;
		_loop = new Thread(Loop)
		{
			IsBackground = true,
			Priority = ThreadPriority.AboveNormal
		};
		_loop.Start();
	}

	private void Loop()
	{
		_thread = Native.GetCurrentThreadId();
		_win = Native.CreateWindowExW(0, "STATIC", "", 0, 0, 0, 0, 0, -3, 0, 0, 0);
		HotkeyReady?.Invoke(Register());
		_proc = OnMouse;
		Native.SetTimer(0, 0, 25u, 0);
		Native.MSG m;
		while (Native.GetMessageW(out m, 0, 0u, 0u) > 0)
		{
			if (m.message == 786)
			{
				Hotkey?.Invoke();
			}
			else if (m.message == 275)
			{
				Tick();
			}
		}
		if (_hook != 0)
		{
			Native.UnhookWindowsHookEx(_hook);
		}
		Native.UnregisterHotKey(_win, 1);
		Native.DestroyWindow(_win);
	}

	private bool Register()
	{
		try
		{
			uint num = 16384u;
			uint num2 = 0u;
			ushort[] array = Keyboard.Parse(_combo.Replace(" ", ""));
			foreach (ushort num3 in array)
			{
				switch (num3)
				{
				case 18:
					num |= 1;
					break;
				case 17:
					num |= 2;
					break;
				case 16:
					num |= 4;
					break;
				case 91:
					num |= 8;
					break;
				default:
					num2 = num3;
					break;
				}
			}
			return num2 != 0 && Native.RegisterHotKey(_win, 1, num, num2);
		}
		catch (FormatException)
		{
			return false;
		}
	}

	private void Tick()
	{
		WinDesktop.TrackWindow();
		if (Armed && _hook == 0)
		{
			_hook = Native.SetWindowsHookExW(14, _proc, Native.GetModuleHandleW(null), 0u);
		}
		if (!Armed)
		{
			if (_hook != 0)
			{
				Native.UnhookWindowsHookEx(_hook);
				_hook = 0;
			}
			_escDown = false;
			_escAt = 0L;
			return;
		}
		short asyncKeyState = Native.GetAsyncKeyState(27);
		bool flag = (asyncKeyState & 0x8000) != 0;
		bool flag2 = (asyncKeyState & 1) != 0;
		if ((flag | flag2) && !_escDown && Environment.TickCount64 - WinDesktop.OwnEscAt > 300)
		{
			if (Environment.TickCount64 - _escAt < 1000)
			{
				_escAt = 0L;
				DoubleEsc?.Invoke();
			}
			else
			{
				_escAt = Environment.TickCount64;
			}
		}
		_escDown = flag;
	}

	private nint OnMouse(int code, nint w, nint l)
	{
		if (code >= 0 && ClicksOnly && (w == 513 || w == 516))
		{
			Native.MSLLHOOKSTRUCT click = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(l);
			if (click.dwExtraInfo != Native.Own)
			{
				ThreadPool.QueueUserWorkItem((object? _) =>
				{
					if (!WinDesktop.Ours(Native.GetAncestor(Native.WindowFromPoint(click.pt), 2u)))
					{
						UserMoved?.Invoke();
					}
				});
			}
		}
		else if (code >= 0 && !ClicksOnly && w == 512)
		{
			Native.MSLLHOOKSTRUCT mSLLHOOKSTRUCT = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(l);
			if (mSLLHOOKSTRUCT.dwExtraInfo != Native.Own)
			{
				long tickCount = Environment.TickCount64;
				if (tickCount - _fromAt > 350)
				{
					_from = mSLLHOOKSTRUCT.pt;
					_fromAt = tickCount;
				}
				else if (Math.Abs(mSLLHOOKSTRUCT.pt.X - _from.X) + Math.Abs(mSLLHOOKSTRUCT.pt.Y - _from.Y) > 50)
				{
					_fromAt = 0L;
					ThreadPool.QueueUserWorkItem((object? _) =>
					{
						UserMoved?.Invoke();
					});
				}
			}
		}
		return Native.CallNextHookEx(_hook, code, w, l);
	}

	public void Close()
	{
		Native.PostThreadMessageW(_thread, 18u, 0, 0);
		_loop.Join(500);
	}
}
