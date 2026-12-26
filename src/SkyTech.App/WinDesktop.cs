using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Forms;
using SkyTech.Core;
using Windows.Media.Control;

namespace SkyTech.App;

public sealed class WinDesktop : IDesktop
{
	private const int MaxW = 1280;

	private static readonly ImageCodecInfo Jpg = ImageCodecInfo.GetImageEncoders().First((ImageCodecInfo c) => c.MimeType == "image/jpeg");

	private readonly Apps _apps = new Apps();

	private readonly Speed _speed;

	private readonly bool _own;

	private (int X, int Y, long At) _inside;

	private static readonly uint Self = (uint)Environment.ProcessId;

	private static volatile nint _lastWindow;

	/// <summary>Quando ogni finestra è stata davanti l'ultima volta.</summary>
	private static readonly ConcurrentDictionary<nint, long> _used = new ConcurrentDictionary<nint, long>();

	private static volatile nint _seen;

	private static readonly bool Blind;

	public static long OwnEscAt;

	private const string NoWindow = "no app window is in front: click or open the app first";

	private static readonly Dictionary<int, string> Kinds;

	private static int _scans;

	public Func<IDisposable>? ClearPath { get; set; }

	public Action<IReadOnlyList<Mark>>? OnDraw { get; set; }

	public Action? OnClear { get; set; }

	public Action<int, int>? OnPointer { get; set; }

	/// <summary>Contorno del pulsante o del campo su cui si agisce.</summary>
	public Action<int, int, int, int>? OnOutline { get; set; }

	public (int Left, int Top, int Width, int Height) Screen { get; }

	public WinDesktop(Speed speed, bool own)
	{
		_speed = speed;
		_own = own;
		Rectangle bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
		Screen = (Left: bounds.X, Top: bounds.Y, Width: bounds.Width, Height: bounds.Height);
		TrackWindow();
	}

	private (Bitmap Bmp, int[] Px) Grab()
	{
		(int Left, int Top, int Width, int Height) screen = Screen;
		int item = screen.Left;
		int item2 = screen.Top;
		int item3 = screen.Width;
		int item4 = screen.Height;
		double num = Math.Min(1.0, 1280.0 / (double)Math.Max(item3, item4));
		int num2 = (int)Math.Round((double)item3 * num);
		int num3 = (int)Math.Round((double)item4 * num);
		Bitmap bitmap = new Bitmap(num2, num3, PixelFormat.Format32bppRgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			nint hdc = graphics.GetHdc();
			nint dC = Native.GetDC(0);
			try
			{
				Native.SetStretchBltMode(hdc, 4);
				Native.StretchBlt(hdc, 0, 0, num2, num3, dC, item, item2, item3, item4, 13369376u);
			}
			finally
			{
				Native.ReleaseDC(0, dC);
				graphics.ReleaseHdc(hdc);
			}
		}
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, num2, num3), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
		int[] array = new int[num2 * num3];
		Marshal.Copy(bitmapData.Scan0, array, 0, array.Length);
		bitmap.UnlockBits(bitmapData);
		return (Bmp: bitmap, Px: array);
	}

	private static Frame Encode(Bitmap bmp, int[] px)
	{
		ulong num = 14695981039346656037uL;
		foreach (int num2 in px)
		{
			num = (num ^ (uint)(num2 & 0xF0F0F0)) * 1099511628211L;
		}
		using MemoryStream memoryStream = new MemoryStream();
		using EncoderParameters encoderParameters = new EncoderParameters(1);
		encoderParameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 72L);
		bmp.Save(memoryStream, Jpg, encoderParameters);
		return new Frame(memoryStream.ToArray(), bmp.Width, bmp.Height, num);
	}

	public Frame Capture()
	{
		TrackWindow();
		var (bitmap, px) = Grab();
		using (bitmap)
		{
			return Encode(bitmap, px);
		}
	}

	public async Task<Frame> SettleAsync(CancellationToken ct)
	{
		await Task.Delay(50, ct);
		Stopwatch clock = Stopwatch.StartNew();
		var (bmp, last) = Grab();
		while (clock.ElapsedMilliseconds < 600)
		{
			await Task.Delay(45, ct);
			(Bitmap Bmp, int[] Px) tuple2 = Grab();
			Bitmap item = tuple2.Bmp;
			int[] item2 = tuple2.Px;
			int num = 0;
			for (int i = 0; i < item2.Length; i += 3)
			{
				if (((item2[i] ^ last[i]) & 0xE0E0E0) != 0)
				{
					num++;
				}
			}
			bmp.Dispose();
			bmp = item;
			last = item2;
			if ((double)(num * 3) < (double)item2.Length * 0.004)
			{
				break;
			}
		}
		TrackWindow();
		using (bmp)
		{
			return Encode(bmp, last);
		}
	}

	public static void TrackWindow()
	{
		nint foregroundWindow = Native.GetForegroundWindow();
		if (foregroundWindow != _seen)
		{
			_seen = foregroundWindow;
			if (foregroundWindow != 0 && !Ours(foregroundWindow) && !Shell(foregroundWindow))
			{
				_lastWindow = foregroundWindow;
				_used[foregroundWindow] = Environment.TickCount64;
			}
		}
	}

	internal static bool Ours(nint h)
	{
		Native.GetWindowThreadProcessId(h, out var pid);
		return pid == Self;
	}

	private static bool Shell(nint h)
	{
		StringBuilder stringBuilder = new StringBuilder(80);
		Native.GetClassNameW(h, stringBuilder, 80);
		switch (stringBuilder.ToString())
		{
		case "Shell_TrayWnd":
		case "Shell_SecondaryTrayWnd":
		case "NotifyIconOverflowWindow":
		case "TopLevelWindowForOverflowXamlIsland":
		case "XamlExplorerHostIslandWindow":
			return true;
		default:
			return false;
		}
	}

	private static nint Front()
	{
		nint foregroundWindow = Native.GetForegroundWindow();
		if (foregroundWindow == 0 || !Ours(foregroundWindow) || _lastWindow == 0 || !Native.IsWindow(_lastWindow))
		{
			return foregroundWindow;
		}
		return _lastWindow;
	}

	private static bool Refocus()
	{
		nint foregroundWindow = Native.GetForegroundWindow();
		if (foregroundWindow == 0 || !Ours(foregroundWindow))
		{
			return true;
		}
		if (_lastWindow == 0 || !Native.IsWindow(_lastWindow) || Native.IsIconic(_lastWindow))
		{
			return false;
		}
		Native.SetForegroundWindow(_lastWindow);
		for (int i = 0; i < 10; i++)
		{
			Thread.Sleep(15);
			foregroundWindow = Native.GetForegroundWindow();
			if (foregroundWindow != 0 && !Ours(foregroundWindow))
			{
				return true;
			}
		}
		return false;
	}

	private static string ProcessName(nint h)
	{
		Native.GetWindowThreadProcessId(h, out var pid);
		try
		{
			using Process process = Process.GetProcessById((int)pid);
			return process.ProcessName;
		}
		catch
		{
			return "";
		}
	}

	private static T Within<T>(int ms, T fallback, Func<T> f)
	{
		if (Blind)
		{
			return fallback;
		}
		Task<T> task = Task.Run(() =>
		{
			try
			{
				return f();
			}
			catch
			{
				return fallback;
			}
		});
		if (!task.Wait(ms))
		{
			return fallback;
		}
		return task.Result;
	}

	public Target TargetAt(int x, int y)
	{
		using (ClearPath?.Invoke())
		{
			nint ancestor = Native.GetAncestor(Native.WindowFromPoint(new Native.POINT
			{
				X = x,
				Y = y
			}), 2u);
			var (name, isPassword) = Within(200, ("", false), () =>
			{
				AutomationElement element = AutomationElement.FromPoint(new System.Windows.Point(x, y));
				ControlType kind = element.Current.ControlType;
				bool button = kind == ControlType.Button || kind == ControlType.MenuItem || kind == ControlType.Slider || kind == ControlType.Hyperlink || kind == ControlType.CheckBox || kind == ControlType.Edit || kind == ControlType.ListItem || kind == ControlType.TabItem;
				string near = "";
				for (int up = 0; (object)element != null && up < 10; up++)
				{
					AutomationElement.AutomationElementInformation current = element.Current;
					if (current.IsPassword)
					{
						return (current.Name ?? "", true);
					}
					if (!button && PlayerClass.IsMatch(current.ClassName ?? ""))
					{
						return ("video player", false);
					}
					if (near.Length == 0 && up < 4 && !string.IsNullOrWhiteSpace(current.Name))
					{
						near = current.Name.Trim();
					}
					if (button && near.Length > 0)
					{
						break;
					}
					element = TreeWalker.ControlViewWalker.GetParent(element);
				}
				return (near, false);
			});
			return new Target(name, ProcessName(ancestor), Native.Title(ancestor), isPassword);
		}
	}

	public Target Focused()
	{
		Refocus();
		nint h = Front();
		var (name, isPassword) = Within(200, ("", false), () =>
		{
			AutomationElement.AutomationElementInformation current = AutomationElement.FocusedElement.Current;
			return (current.Name ?? "", current.IsPassword);
		});
		return new Target(name, ProcessName(h), Native.Title(h), isPassword);
	}

	public async Task<IReadOnlyList<UiElement>> ElementsAsync(CancellationToken ct)
	{
		// Una scansione lenta (pagine molto grandi) non deve lasciare senza elenco quella dopo.
		if (Blind || Interlocked.Increment(ref _scans) > 3)
		{
			if (!Blind)
			{
				Interlocked.Decrement(ref _scans);
			}
			return Array.Empty<UiElement>();
		}
		Stopwatch clock = Stopwatch.StartNew();
		nint h = Front();
		if (h == 0)
		{
			Interlocked.Decrement(ref _scans);
			return Array.Empty<UiElement>();
		}
		(int l, int t, int w, int hh) = Screen;
		Task<IReadOnlyList<UiElement>> scan = Task.Run((Func<IReadOnlyList<UiElement>>)(() =>
		{
			try
			{
				return Scan(h, l, t, w, hh);
			}
			finally
			{
				Interlocked.Decrement(ref _scans);
			}
		}));
		if (await Task.WhenAny(scan, Task.Delay(700, ct)) != scan)
		{
			ct.ThrowIfCancellationRequested();
			Store.Log("elementi: oltre 700 ms");
			return Array.Empty<UiElement>();
		}
		IReadOnlyList<UiElement> list = await scan;
		Store.Log($"elementi: {list.Count} in {clock.ElapsedMilliseconds} ms");
		return list;
	}

	private static IReadOnlyList<UiElement> Scan(nint h, int l, int t, int w, int hh)
	{
		try
		{
			// La radice si prende prima di attivare la richiesta: con AutomationElementMode.None
			// arriverebbe senza riferimento, FindAll fallirebbe e l'elenco resterebbe sempre vuoto.
			AutomationElement root = AutomationElement.FromHandle(h);
			CacheRequest cacheRequest = new CacheRequest
			{
				TreeScope = TreeScope.Element,
				AutomationElementMode = AutomationElementMode.None
			};
			cacheRequest.Add(AutomationElement.NameProperty);
			cacheRequest.Add(AutomationElement.ControlTypeProperty);
			cacheRequest.Add(AutomationElement.BoundingRectangleProperty);
			OrCondition kinds = new OrCondition(Kinds.Keys.Select((int k) => (System.Windows.Automation.Condition)new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.LookupById(k))).ToArray());
			AndCondition wanted = new AndCondition(kinds, new PropertyCondition(AutomationElement.IsOffscreenProperty, false), new PropertyCondition(AutomationElement.IsEnabledProperty, true));
			AutomationElementCollection found;
			using (cacheRequest.Activate())
			{
				found = root.FindAll(TreeScope.Descendants, wanted);
			}
			List<UiElement> list = new List<UiElement>();
			HashSet<(string, int, int)> seen = new HashSet<(string, int, int)>();
			int tabs = 0;
			foreach (AutomationElement item in found)
			{
				AutomationElement.AutomationElementInformation cached = item.Cached;
				Rect r = cached.BoundingRectangle;
				if (r.IsEmpty || r.Width < 4.0 || r.Height < 4.0)
				{
					continue;
				}
				int x = (int)(r.X + r.Width / 2.0);
				int y = (int)(r.Y + r.Height / 2.0);
				if (x < l || y < t || x >= l + w || y >= t + hh)
				{
					continue;
				}
				string name = (cached.Name ?? "").ReplaceLineEndings(" ").Replace('"', '\'').Trim();
				string kind = Kinds[cached.ControlType.Id];
				if (name.Length == 0 && kind != "field" && kind != "combo")
				{
					continue;
				}
				// Tante schede aperte non devono togliere posto a quello che c'è nella pagina.
				if (kind == "tab" && ++tabs > 12)
				{
					continue;
				}
				name = (name.Length > 50) ? name.Substring(0, 50) : name;
				if (!seen.Add((name, x / 6, y / 6)))
				{
					continue;
				}
				list.Add(new UiElement(kind, name, x, y));
				if (list.Count == 150)
				{
					break;
				}
			}
			return list;
		}
		catch (Exception ex)
		{
			Store.Log("elementi: errore " + ex.GetType().Name + ": " + ex.Message);
			return Array.Empty<UiElement>();
		}
	}

	private static void Send(params Native.INPUT[] i)
	{
		if (i.Length != 0 && Native.SendInput((uint)i.Length, i, Marshal.SizeOf<Native.INPUT>()) == 0)
		{
			throw new InvalidOperationException("Windows blocked the input: the active app probably runs as administrator");
		}
	}

	private static Native.INPUT Mouse(uint flags, int x = 0, int y = 0, int data = 0)
	{
		int systemMetrics = Native.GetSystemMetrics(76);
		int systemMetrics2 = Native.GetSystemMetrics(77);
		int systemMetrics3 = Native.GetSystemMetrics(78);
		int systemMetrics4 = Native.GetSystemMetrics(79);
		Native.MOUSEINPUT mi = new Native.MOUSEINPUT
		{
			dwFlags = flags,
			mouseData = (uint)data,
			dwExtraInfo = Native.Own
		};
		if ((flags & 1) != 0)
		{
			mi.dwFlags |= 49152u;
			mi.dx = (int)Math.Ceiling((double)(x - systemMetrics) * 65536.0 / (double)systemMetrics3) + 1;
			mi.dy = (int)Math.Ceiling((double)(y - systemMetrics2) * 65536.0 / (double)systemMetrics4) + 1;
		}
		return new Native.INPUT
		{
			type = 0u,
			u = new Native.INPUTUNION
			{
				mi = mi
			}
		};
	}

	public async Task MoveAsync(int x, int y, CancellationToken ct)
	{
		Native.GetCursorPos(out var p);
		double num = Math.Sqrt(Math.Pow(x - p.X, 2.0) + Math.Pow(y - p.Y, 2.0));
		int total = _speed switch
		{
			Speed.Calma => 420, 
			Speed.Equilibrata => 150, 
			_ => 40, 
		};
		if (num > 6.0)
		{
			Stopwatch c = Stopwatch.StartNew();
			while (c.ElapsedMilliseconds < total)
			{
				ct.ThrowIfCancellationRequested();
				double num2 = 1.0 - Math.Pow(1.0 - Math.Min(1.0, c.Elapsed.TotalMilliseconds / (double)total), 3.0);
				int num3 = (int)((double)p.X + (double)(x - p.X) * num2);
				int num4 = (int)((double)p.Y + (double)(y - p.Y) * num2);
				Send(Mouse(1u, num3, num4));
				OnPointer?.Invoke(num3, num4);
				await Task.Delay(8, ct);
			}
		}
		ct.ThrowIfCancellationRequested();
		Send(Mouse(1u, x, y));
		OnPointer?.Invoke(x, y);
	}

	public void Point(int x, int y)
	{
		OnPointer?.Invoke(x, y);
	}

	/// <summary>
	/// Preme l'elemento dall'interno dell'app, senza toccare il mouse vero.
	/// Restituisce il modo usato, oppure "" se quell'elemento non lo permette.
	/// </summary>
	private void Outline(Rect r)
	{
		if (!r.IsEmpty && r.Width >= 8.0 && r.Height >= 8.0 && r.Width * r.Height < 0.35 * Screen.Width * Screen.Height)
		{
			OnOutline?.Invoke((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
		}
	}

	public string? Known(string name)
	{
		return Apps.Known(name);
	}

	public bool Awake()
	{
		// Durante un cambio di finestra il valore è zero per un attimo.
		for (int i = 0; i < 12; i++)
		{
			if (Native.GetForegroundWindow() != 0)
			{
				return true;
			}
			Thread.Sleep(60);
		}
		return false;
	}

	public string? Locked()
	{
		nint h = Front();
		if (h == 0 || Environment.IsPrivilegedProcess || Ours(h) || Shell(h) || !Native.Elevated(h))
		{
			return null;
		}
		return Native.Title(h);
	}

	private string PressInside(int x, int y)
	{
		using (ClearPath?.Invoke())
		{
			Task<string> task = Task.Run(() =>
			{
				try
				{
					AutomationElement e = AutomationElement.FromPoint(new System.Windows.Point(x, y));
					for (int i = 0; (object)e != null && i < 4; i++)
					{
						AutomationElement.AutomationElementInformation info = e.Current;
						Rect r = info.BoundingRectangle;
						if (info.IsPassword || (i > 0 && r.Width * r.Height > 0.4 * Screen.Width * Screen.Height))
						{
							return "";
						}
						if (i == 0)
						{
							Outline(r);
						}
						string how = Press(e, info.ControlType);
						if (how.Length > 0)
						{
							return how;
						}
						e = TreeWalker.ControlViewWalker.GetParent(e);
					}
				}
				catch (Exception ex)
				{
					Store.Log("clic interno: " + ex.GetType().Name);
				}
				return "";
			});
			// Se il pulsante apre una finestra che blocca, la chiamata torna solo alla chiusura: il clic è comunque partito.
			return task.Wait(800) ? task.Result : "in corso";
		}
	}

	private static string Press(AutomationElement e, ControlType type)
	{
		object p;
		if (type == ControlType.Edit)
		{
			e.SetFocus();
			return "campo";
		}
		bool choice = type == ControlType.TabItem || type == ControlType.ListItem || type == ControlType.TreeItem || type == ControlType.RadioButton || type == ControlType.DataItem;
		if (choice && e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p))
		{
			((SelectionItemPattern)p).Select();
			return "selezione";
		}
		if (type != ControlType.CheckBox && e.TryGetCurrentPattern(InvokePattern.Pattern, out p))
		{
			((InvokePattern)p).Invoke();
			return "pulsante";
		}
		if (e.TryGetCurrentPattern(TogglePattern.Pattern, out p))
		{
			((TogglePattern)p).Toggle();
			return "spunta";
		}
		if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out p))
		{
			ExpandCollapsePattern menu = (ExpandCollapsePattern)p;
			if (menu.Current.ExpandCollapseState == ExpandCollapseState.LeafNode)
			{
				return "";
			}
			if (menu.Current.ExpandCollapseState == ExpandCollapseState.Expanded)
			{
				menu.Collapse();
			}
			else
			{
				menu.Expand();
			}
			return "menu";
		}
		return "";
	}

	/// <summary>Quando serve il mouse vero, dopo l'uso torna dov'era.</summary>
	private async Task BorrowMouse(Func<Task> use)
	{
		if (!_own)
		{
			await use();
			return;
		}
		Native.GetCursorPos(out Native.POINT was);
		try
		{
			await use();
			await Task.Delay(30);
		}
		finally
		{
			Send(Mouse(1u, was.X, was.Y));
		}
	}

	public async Task ClickAsync(int x, int y, string button, int count, CancellationToken ct)
	{
		if (_own && !Blind && button == "left" && count == 1)
		{
			// Stesso punto poco dopo: il clic interno non ha avuto effetto, quindi si passa al mouse vero.
			bool again = Math.Abs(_inside.X - x) + Math.Abs(_inside.Y - y) < 8 && Environment.TickCount64 - _inside.At < 10000;
			if (!again)
			{
				Point(x, y);
				Stopwatch clock = Stopwatch.StartNew();
				string how = await Task.Run(() => PressInside(x, y), ct);
				if (how.Length > 0)
				{
					_inside = (x, y, Environment.TickCount64);
					Store.Log($"clic interno ({how}) in {clock.ElapsedMilliseconds} ms");
					return;
				}
			}
			_inside = default;
			Store.Log("clic col mouse");
		}
		if (Blind)
		{
			// Nelle prove non ci sono elementi veri: un contorno finto basta a vederlo.
			Outline(new Rect(x - 60, y - 14, 120.0, 28.0));
		}
		await BorrowMouse(() => RealClickAsync(x, y, button, count, ct));
	}

	private async Task RealClickAsync(int x, int y, string button, int count, CancellationToken ct)
	{
		await MoveAsync(x, y, ct);
		using (ClearPath?.Invoke())
		{
			uint down;
			uint up;
			if (!(button == "right"))
			{
				down = 2u;
				up = 4u;
			}
			else
			{
				down = 8u;
				up = 16u;
			}
			for (int i = 0; i < count; i++)
			{
				Send(Mouse(down), Mouse(up));
				if (i + 1 < count)
				{
					await Task.Delay(40, ct);
				}
			}
			await Task.Delay(25, ct);
		}
	}

	public Task DragAsync(int x, int y, int toX, int toY, CancellationToken ct)
	{
		return BorrowMouse(() => RealDragAsync(x, y, toX, toY, ct));
	}

	private async Task RealDragAsync(int x, int y, int toX, int toY, CancellationToken ct)
	{
		await MoveAsync(x, y, ct);
		using (ClearPath?.Invoke())
		{
			Send(Mouse(2u));
			try
			{
				for (int i = 1; i <= 16; i++)
				{
					await Task.Delay(10, ct);
					Send(Mouse(1u, x + (toX - x) * i / 16, y + (toY - y) * i / 16));
				}
				await Task.Delay(60, ct);
			}
			finally
			{
				Send(Mouse(4u));
			}
		}
	}

	public Task ScrollAsync(int x, int y, string direction, int amount, CancellationToken ct)
	{
		return BorrowMouse(() => RealScrollAsync(x, y, direction, amount, ct));
	}

	private async Task RealScrollAsync(int x, int y, string direction, int amount, CancellationToken ct)
	{
		await MoveAsync(x, y, ct);
		using (ClearPath?.Invoke())
		{
			string text = direction;
			bool flag = ((text == "left" || text == "right") ? true : false);
			bool side = flag;
			text = direction;
			flag = ((text == "up" || text == "right") ? true : false);
			int step = (flag ? 120 : (-120));
			for (int i = 0; i < amount; i++)
			{
				Send(Mouse(side ? 4096u : 2048u, 0, 0, step));
				await Task.Delay(6, ct);
			}
		}
	}

	private static Native.INPUT Key(ushort vk, bool up, ushort scan = 0, bool unicode = false)
	{
		uint num = (uint)((up ? 2 : 0) | (unicode ? 4 : 0));
		bool flag;
		switch (vk)
		{
		case 33:
		case 34:
		case 35:
		case 36:
		case 37:
		case 38:
		case 39:
		case 40:
		case 41:
		case 42:
		case 43:
		case 44:
		case 45:
		case 46:
		case 91:
		case 92:
		case 93:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			num |= 1;
		}
		return new Native.INPUT
		{
			type = 1u,
			u = new Native.INPUTUNION
			{
				ki = new Native.KEYBDINPUT
				{
					wVk = vk,
					wScan = scan,
					dwFlags = num,
					dwExtraInfo = Native.Own
				}
			}
		};
	}

	public async Task TypeAsync(string text, CancellationToken ct)
	{
		if (!Refocus())
		{
			throw new InvalidOperationException("no app window is in front: click or open the app first");
		}
		text = text.Replace("\r\n", "\n");
		int block = _speed switch
		{
			Speed.Calma => 2, 
			Speed.Equilibrata => 12, 
			_ => 40, 
		};
		for (int i = 0; i < text.Length; i += block)
		{
			ct.ThrowIfCancellationRequested();
			List<Native.INPUT> list = new List<Native.INPUT>();
			ReadOnlySpan<char> readOnlySpan = text.AsSpan(i, Math.Min(block, text.Length - i));
			for (int j = 0; j < readOnlySpan.Length; j++)
			{
				char c = readOnlySpan[j];
				if ((c == '\t' || c == '\n') ? true : false)
				{
					ushort vk = (ushort)((c == '\n') ? 13 : 9);
					list.Add(Key(vk, up: false, 0));
					list.Add(Key(vk, up: true, 0));
				}
				else
				{
					list.Add(Key(0, up: false, c, unicode: true));
					list.Add(Key(0, up: true, c, unicode: true));
				}
			}
			Send(list.ToArray());
			await Task.Delay((_speed == Speed.Calma) ? 30 : 8, ct);
		}
	}

	public async Task PressAsync(string keys, CancellationToken ct)
	{
		if (!Refocus() && !Regex.IsMatch(keys, "win|volume|playpause|track", RegexOptions.IgnoreCase))
		{
			throw new InvalidOperationException("no app window is in front: click or open the app first");
		}
		string[] array = keys.Replace(" + ", "+").Split(new char[2] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string combo in array)
		{
			ct.ThrowIfCancellationRequested();
			ushort[] array2 = Keyboard.Parse(combo);
			if (((ReadOnlySpan<ushort>)array2).Contains((ushort)27))
			{
				OwnEscAt = Environment.TickCount64;
			}
			List<Native.INPUT> list = new List<Native.INPUT>();
			list.AddRange(array2.Select((ushort k) => Key(k, up: false, 0)));
			list.AddRange(from k in array2.Reverse()
				select Key(k, up: true, 0));
			Send(list.ToArray());
			await Task.Delay(35, ct);
		}
	}

	/// <summary>Contenitori dei lettori più diffusi. Un clic lì, fuori dai pulsanti, fa partire o ferma il video.</summary>
	private static readonly Regex PlayerClass = new Regex("html5-video-player|html5-main-video|video-stream|video-js|\\bvjs-|jw-video|jwplayer|shaka|plyr|ytd-player|video-player", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public string Volume(string to)
	{
		to = to.Trim().TrimEnd('%').ToLowerInvariant();
		string level = Loudness.Set(to);
		if (level.Length == 0 && to is "up" or "down" or "mute")
		{
			// Senza il comando diretto restano i tasti della tastiera.
			PressAsync((to == "mute") ? "volumemute" : string.Join(' ', Enumerable.Repeat("volume" + to, 5)), CancellationToken.None).Wait();
			return "changed";
		}
		return level;
	}

	public async Task<bool> MediaAsync(bool play, bool here, CancellationToken ct)
	{
		Stopwatch clock = Stopwatch.StartNew();
		string how = "nessun lettore risponde";
		try
		{
			GlobalSystemMediaTransportControlsSessionManager manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
			List<GlobalSystemMediaTransportControlsSession> all = manager.GetSessions().ToList();
			// Prima il lettore della finestra davanti, poi quello che Windows considera attivo.
			string front = ProcessName(Front());
			GlobalSystemMediaTransportControlsSession? mine = all.FirstOrDefault((GlobalSystemMediaTransportControlsSession s) => front.Length > 0 && s.SourceAppUserModelId.Contains(front, StringComparison.OrdinalIgnoreCase));
			GlobalSystemMediaTransportControlsSession? one = here ? mine : play ? (mine ?? manager.GetCurrentSession() ?? all.FirstOrDefault()) : ((mine != null && Playing(mine)) ? mine : all.FirstOrDefault(Playing) ?? mine);
			// VLC non si fa comandare così: meglio dirlo che far partire un altro lettore.
			if (one == null || (mine == null && front.Equals("vlc", StringComparison.OrdinalIgnoreCase)))
			{
				return false;
			}
			if (Playing(one) == play)
			{
				how = "era già così";
				return true;
			}
			if (play ? await one.TryPlayAsync() : await one.TryPauseAsync())
			{
				long sent = clock.ElapsedMilliseconds;
				while (Playing(one) != play && clock.ElapsedMilliseconds - sent < 1500)
				{
					await Task.Delay(40, ct);
				}
			}
			how = (Playing(one) == play) ? "fatto" : "il lettore non ha obbedito";
			return Playing(one) == play;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			how = ex.GetType().Name;
			return false;
		}
		finally
		{
			Store.Log($"{(play ? "play" : "pausa")}: {how}, {clock.ElapsedMilliseconds} ms");
		}
	}

	private static bool Playing(GlobalSystemMediaTransportControlsSession s)
	{
		return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
	}

	public async Task<string> OpenAsync(string target, CancellationToken ct)
	{
		nint before = Native.GetForegroundWindow();
		string title = Native.Title(before);
		HashSet<nint> old = Windows().ToHashSet();
		Launched app = await Task.Run(() => _apps.Launch(target, Back), ct);
		if (app.Back && !app.Web)
		{
			return "";
		}
		if (app.Error.Length > 0)
		{
			// Non è tra le app installate, ma forse è già aperta: giochi, programmi portatili.
			Launched open = new Launched("", target);
			nint window = Windows().FirstOrDefault((nint h) => Belongs(h, open));
			if (window == 0)
			{
				return app.Error;
			}
			app = open;
		}
		Stopwatch c = Stopwatch.StartNew();
		if (app.Web)
		{
			// Con il browser già davanti la finestra resta la stessa: a cambiare è il titolo.
			while (c.ElapsedMilliseconds < 1200)
			{
				await Task.Delay(30, ct);
				nint h = Native.GetForegroundWindow();
				if (h == before && before != 0 && Native.Title(before) != title)
				{
					break;
				}
				if (h != 0 && h != before && !Ours(h))
				{
					_lastWindow = h;
					break;
				}
			}
			return "";
		}
		// Finché la finestra dell'app non è davanti non si va avanti: i passi dopo scriverebbero in quella sbagliata.
		long pushed = 0L;
		bool seen = false;
		nint last = 0;
		long since = 0L;
		while (c.ElapsedMilliseconds < 9000)
		{
			await Task.Delay(40, ct);
			nint front = Native.GetForegroundWindow();
			bool other = front != 0 && front != before && !Ours(front) && !Shell(front);
			bool mine = front != 0 && !Ours(front) && !Shell(front) && Belongs(front, app);
			if (front != last)
			{
				last = front;
				since = c.ElapsedMilliseconds;
			}
			// Una finestra nuova che non si riconosce vale solo se ha un titolo e resta: le altre sono lampi di avvio.
			bool fresh = !old.Contains(front) && Native.Title(front).Length > 0 && c.ElapsedMilliseconds - since >= 200;
			if ((other && ((mine && c.ElapsedMilliseconds - since >= 100) || fresh || c.ElapsedMilliseconds > 2500)) || (front == before && mine && c.ElapsedMilliseconds > 700))
			{
				_lastWindow = front;
				Store.Log($"app davanti in {c.ElapsedMilliseconds} ms{(pushed > 0 ? ", portata davanti da SkyTech" : "")}");
				return "";
			}
			if (c.ElapsedMilliseconds < 500 || c.ElapsedMilliseconds - pushed < 300)
			{
				continue;
			}
			// Windows spesso apre l'app dietro alle altre finestre.
			List<nint> now = Windows();
			nint found = now.FirstOrDefault((nint h) => !old.Contains(h) && Belongs(h, app));
			if (found == 0 && c.ElapsedMilliseconds > 900)
			{
				found = now.FirstOrDefault((nint h) => Belongs(h, app));
			}
			if (found == 0 && c.ElapsedMilliseconds > 1200)
			{
				found = now.FirstOrDefault((nint h) => !old.Contains(h));
			}
			if (found != 0)
			{
				seen = true;
				pushed = c.ElapsedMilliseconds;
				Raise(found);
			}
		}
		Store.Log("app non arrivata davanti: " + (seen ? "finestra trovata" : "nessuna finestra"));
		return seen
			? (app.Name + " is open but Windows keeps it behind the other windows: click its icon on the taskbar")
			: (app.Name + " is starting and its window is not ready yet: wait 3000, then look. Do not open it again and do not use the Windows search");
	}

	/// <summary>Le finestre che una persona vedrebbe con Alt+Tab, dalla più in alto.</summary>
	private static readonly Regex Browsers = new Regex("^(chrome|msedge|firefox|brave|opera|vivaldi)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	/// <summary>
	/// Se il programma è già aperto torna la sua finestra, com'era: anche ridotta a icona. Un indirizzo va in una nuova scheda
	/// della finestra del browser usata per ultima, quindi con lo stesso account.
	/// </summary>
	private static bool Back(Launched app)
	{
		List<nint> all = Windows();
		nint window = app.Web
			? Latest(all.Where((nint h) => Browsers.IsMatch(ProcessName(h))))
			: Latest(all.Where((nint h) => Belongs(h, app)));
		if (window == 0)
		{
			return false;
		}
		string title = Native.Title(window);
		// Nel Blocco note con un documento aperto si scriverebbe sopra il lavoro della persona.
		if (ProcessName(window).Equals("notepad", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(title, "^\\*?(Senza titolo|Untitled|بدون عنوان|بلا عنوان)", RegexOptions.IgnoreCase))
		{
			return false;
		}
		Raise(window);
		_lastWindow = window;
		if (!app.Web)
		{
			Store.Log("era già aperto: riportato davanti");
			return true;
		}
		Uri address = new Uri(app.Name);
		if (address.AbsolutePath.Trim('/').Length == 0 && address.Query.Length == 0 && Tab(window, (string tab) => (" " + AppNames.Plain(tab) + " ").Contains(" " + Site(address) + " ")))
		{
			Store.Log("sito già aperto: torno alla sua scheda");
			return true;
		}
		string exe = Native.ProcessPath(window);
		if (exe.Length == 0)
		{
			return false;
		}
		// Il browser mette la scheda nell'ultima finestra attiva: le si dà il tempo di diventarlo.
		Thread.Sleep(120);
		Process.Start(new ProcessStartInfo(exe) { ArgumentList = { app.Name } })?.Dispose();
		Store.Log("nuova scheda nella finestra già aperta");
		return true;
	}

	private static string Site(Uri address)
	{
		string[] parts = address.Host.Split('.');
		return (parts[0] == "mail") ? "gmail" : ((parts.Length >= 2) ? parts[^2] : parts[0]);
	}

	/// <summary>Fra più finestre quella usata per ultima; Windows le elenca dalla più recente, ma le ridotte a icona vanno in fondo.</summary>
	private static nint Latest(IEnumerable<nint> windows)
	{
		List<nint> list = windows.ToList();
		return list.OrderByDescending((nint h) => _used.TryGetValue(h, out long at) ? at : 0L).FirstOrDefault();
	}

	/// <summary>Una scheda aperta, in qualunque browser, che si chiama così.</summary>
	internal static bool TabNamed(string name)
	{
		string wanted = AppNames.Plain(name);
		if (wanted.Length < 3)
		{
			return false;
		}
		foreach (nint window in Windows().Where((nint h) => Browsers.IsMatch(ProcessName(h))).Take(4))
		{
			if (Tab(window, (string tab) => (" " + AppNames.Plain(tab) + " ").Contains(" " + wanted + " ")))
			{
				Raise(window);
				_lastWindow = window;
				return true;
			}
		}
		return false;
	}

	/// <summary>Cerca fra le schede aperte quella giusta e la mostra.</summary>
	private static bool Tab(nint window, Func<string, bool> matches)
	{
		return Within(700, false, () =>
		{
			AutomationElementCollection tabs = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
			SelectionItemPattern? first = null;
			foreach (AutomationElement tab in tabs)
			{
				if (matches(tab.Current.Name) && tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object pattern))
				{
					SelectionItemPattern item = (SelectionItemPattern)pattern;
					if (item.Current.IsSelected)
					{
						// È già quella che la persona sta guardando.
						return true;
					}
					first ??= item;
				}
			}
			first?.Select();
			return first != null;
		});
	}

	private static List<nint> Windows()
	{
		List<nint> list = new List<nint>();
		Native.EnumWindows((nint h, nint _) =>
		{
			if (Native.IsWindowVisible(h) && !Ours(h) && !Shell(h) && (Native.GetWindowLongPtr(h, -20) & Native.WS_EX_TOOLWINDOW) == 0 && Native.Title(h).Length > 0
				&& (Native.DwmGetWindowAttribute(h, 14, out int cloaked, 4) != 0 || cloaked == 0))
			{
				list.Add(h);
			}
			return true;
		}, 0);
		return list;
	}

	private static bool Belongs(nint h, Launched app)
	{
		string process = ProcessName(h);
		if (app.Exe.Length > 0 && process.Equals(app.Exe, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (app.Id.Contains('!') && Native.AppId(h).Equals(app.Id, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (app.Id.Contains("_crx_") && Regex.IsMatch(process, "^(chrome|msedge|brave)$", RegexOptions.IgnoreCase))
		{
			// App installata dal browser: ha una finestra sua, senza il nome del browser nel titolo.
			string own = Native.Title(h);
			return !Regex.IsMatch(own, "(Chrome|Edge|Brave)$") && AppNames.Score(app.Name, own) >= 75;
		}
		// Una scheda del browser con lo stesso nome non è l'app.
		return !Regex.IsMatch(process, "^(chrome|msedge|firefox|brave|opera|vivaldi|iexplore)$", RegexOptions.IgnoreCase)
			&& (AppNames.Score(app.Name, process) >= 78 || AppNames.Score(app.Name, Native.Title(h)) >= 75);
	}

	/// <summary>Porta una finestra davanti anche quando Windows la terrebbe dietro.</summary>
	private static void Raise(nint h)
	{
		if (Native.IsIconic(h))
		{
			Native.ShowWindow(h, 9);
		}
		if (Native.SetForegroundWindow(h) && Native.GetForegroundWindow() == h)
		{
			return;
		}
		uint me = Native.GetCurrentThreadId();
		uint front = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
		bool joined = front != 0 && front != me && Native.AttachThreadInput(me, front, on: true);
		try
		{
			Native.BringWindowToTop(h);
			Native.SetForegroundWindow(h);
		}
		finally
		{
			if (joined)
			{
				Native.AttachThreadInput(me, front, on: false);
			}
		}
	}

	public void Draw(IReadOnlyList<Mark> marks)
	{
		OnDraw?.Invoke(marks);
	}

	public void ClearMarks()
	{
		OnClear?.Invoke();
	}

	static WinDesktop()
	{
		string environmentVariable = Environment.GetEnvironmentVariable("SKYTECH_ENDPOINT");
		Blind = environmentVariable != null && environmentVariable.Length > 0;
		Kinds = new Dictionary<int, string>
		{
			[ControlType.Button.Id] = "button",
			[ControlType.Hyperlink.Id] = "link",
			[ControlType.Edit.Id] = "field",
			[ControlType.MenuItem.Id] = "menu",
			[ControlType.ListItem.Id] = "item",
			[ControlType.TabItem.Id] = "tab",
			[ControlType.CheckBox.Id] = "check",
			[ControlType.RadioButton.Id] = "radio",
			[ControlType.ComboBox.Id] = "combo",
			[ControlType.TreeItem.Id] = "tree",
			[ControlType.SplitButton.Id] = "button",
			[ControlType.DataItem.Id] = "row"
		};
	}
}
