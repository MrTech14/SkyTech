using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SkyTech.Core;

namespace SkyTech.App;

public partial class Panel : Window
{
	private sealed class Undo(Action a) : IDisposable
	{
		public void Dispose()
		{
			a();
		}
	}

	private const double InputWidth = 230.0;

	private const double TextWidth = 230.0;

	private readonly DispatcherTimer _hover = new DispatcherTimer();

	private readonly DispatcherTimer _forget = new DispatcherTimer();

	private nint _h;

	private AgentState _state;

	private bool _mic;

	private bool _over;

	private string _line = "";

	private string _rest = "Scrivi cosa fare";

	private double _wide;

	private bool _asking;

	/// <summary>Nel riquadro c'è un testo da leggere: resta finché la persona non lo chiude o chiede altro.</summary>
	private bool _noted;

	private Point? _down;

	private Action? _first;

	private Action? _second;

	public event Action<string>? Said;

	public event Action? MicToggled;

	public event Action? StopAsked;

	public event Action? ContinueAsked;

	public event Action? SettingsAsked;

	public event Action<bool>? Answered;

	public Panel()
	{
		InitializeComponent();
		Translate.Apply(this);
		Input.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Hint.Visibility = ((Input.Text.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
			Input.FlowDirection = Translate.Way((Input.Text.Length > 0) ? Input.Text : Hint.Text);
		};
		Input.IsKeyboardFocusWithinChanged += (object _, DependencyPropertyChangedEventArgs _) => Arrange();
		Pill.MouseMove += (object _, MouseEventArgs _) =>
		{
			// Sopra il microfono la pillola non si apre: il pulsante scapperebbe da sotto il mouse.
			if (!_over && !_hover.IsEnabled && _state == AgentState.Fermo && !MicBtn.IsMouseOver)
			{
				Hover(180.0);
			}
		};
		Deactivated += (object? _, EventArgs _) =>
		{
			System.Windows.Input.Keyboard.ClearFocus();
			Arrange();
		};
		_hover.Tick += (object? _, EventArgs _) =>
		{
			bool on = OnPill() && _state == AgentState.Fermo;
			if (on && !_over && MicBtn.IsMouseOver)
			{
				on = false;
			}
			_over = on;
			if (on)
			{
				Hover(500.0);
			}
			else
			{
				_hover.Stop();
			}
			Arrange();
		};
		_forget.Tick += (object? _, EventArgs _) =>
		{
			_forget.Stop();
			Rest();
		};
		SourceInitialized += (object? _, EventArgs _) =>
		{
			_h = new WindowInteropHelper(this).Handle;
			Native.Ex(_h, 128);
			Native.HideFromCapture(_h);
		};
		Rect workArea = SystemParameters.WorkArea;
		Left = workArea.Left + (workArea.Width - Width) / 2.0;
		Top = workArea.Top;
		Show(AgentState.Fermo, mic: false);
	}

	public AgentState State => _state;

	/// <summary>Testo guida della casella quando SkyTech è a riposo.</summary>
	public string RestHint
	{
		set
		{
			_rest = value;
			Arrange();
		}
	}

	public IDisposable LetThrough()
	{
		Native.Ex(_h, 32);
		return new Undo(() =>
		{
			Native.Ex(_h, 0, 32);
		});
	}

	private void Raise()
	{
		if (_h != 0)
		{
			Native.SetWindowPos(_h, -1, 0, 0, 0, 0, 19u);
		}
	}

	public void Show(AgentState s, bool mic)
	{
		Raise();
		_state = s;
		_mic = mic;
		bool on = s != AgentState.Fermo;
		bool talking = on && mic;
		StopBtn.Visibility = (on ? Visibility.Visible : Visibility.Collapsed);
		ResumeBtn.Visibility = ((s == AgentState.Pausa) ? Visibility.Visible : Visibility.Collapsed);
		MicBtn.Background = (talking ? (Brush)FindResource("Chute") : Brushes.Transparent);
		MicIcon.Stroke = (Brush)FindResource(talking ? "Night" : "Cloud");
		MicBtn.ToolTip = (talking ? Tongue.Of("Silenzia il microfono") : Tongue.Of("Parla"));
		Ball.Opacity = ((s == AgentState.Pausa) ? 0.45 : 1.0);
		bool busy = s == AgentState.Collegamento || s == AgentState.Lavoro;
		Spin.Visibility = (busy ? Visibility.Visible : Visibility.Hidden);
		if (busy && SystemParameters.ClientAreaAnimation)
		{
			Turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.0, 360.0, TimeSpan.FromSeconds(0.9))
			{
				RepeatBehavior = RepeatBehavior.Forever
			});
		}
		else
		{
			Turn.BeginAnimation(RotateTransform.AngleProperty, null);
		}
		if (_asking && s != AgentState.Conferma)
		{
			_asking = false;
			Bubble.Visibility = Visibility.Collapsed;
		}
		if (!talking)
		{
			SetLevel(0.0);
		}
		Arrange();
	}

	private static string Label(AgentState s, bool mic)
	{
		return s switch
		{
			AgentState.Collegamento => Tongue.Of(mic ? "Parla pure" : "Mi collego"), 
			AgentState.Ascolto => mic ? Tongue.Of("Ti ascolto") : Tongue.Of("Dimmi pure"), 
			AgentState.Lavoro => Tongue.Of("Ci penso io"), 
			AgentState.Conferma => Tongue.Of("Serve il tuo sì"), 
			AgentState.Pausa => Tongue.Of("In pausa"), 
			_ => "", 
		};
	}

	/// <summary>Torna alla sola pillola.</summary>
	public void Rest()
	{
		_forget.Stop();
		_line = "";
		if (!_asking && !_noted)
		{
			Bubble.Visibility = Visibility.Collapsed;
		}
		Arrange();
	}

	/// <summary>Mostra un testo: nella pillola se ci sta, altrimenti nel riquadro sotto.</summary>
	public void Line(string t, double seconds = 0.0)
	{
		Raise();
		_forget.Stop();
		t = t.ReplaceLineEndings(" ").Trim();
		if (_asking)
		{
			_line = t;
			return;
		}
		if (t.Length == 0)
		{
			Rest();
			return;
		}
		if (_noted)
		{
			_line = (Measure(t) <= TextWidth) ? t : "";
		}
		else if (Measure(t) <= TextWidth)
		{
			_line = t;
			Bubble.Visibility = Visibility.Collapsed;
		}
		else
		{
			_line = "";
			Card(t, warn: false, null, null, null, null);
		}
		if (seconds > 0.0)
		{
			_forget.Interval = TimeSpan.FromSeconds(seconds);
			_forget.Start();
		}
		Arrange();
	}

	/// <summary>Mostra un testo lungo, con le sue righe, finché la persona non lo chiude.</summary>
	public void Note(string t)
	{
		Raise();
		_forget.Stop();
		_line = "";
		Card(t.ReplaceLineEndings("\n").Trim(), warn: false, null, null, null, null);
		_noted = true;
		Arrange();
	}

	/// <summary>Mostra un problema per intero, con al massimo due pulsanti per risolverlo.</summary>
	public void Problem(string t, string? first = null, Action? firstDo = null, string? second = null, Action? secondDo = null)
	{
		Raise();
		_forget.Stop();
		_line = "";
		Card(t, warn: true, first, firstDo, second, secondDo);
		Arrange();
	}

	public void AskHint(string hint)
	{
		if (_asking)
		{
			SayText.Text = hint;
			SayText.Visibility = ((hint.Length > 0) ? Visibility.Visible : Visibility.Collapsed);
		}
	}

	/// <summary>La domanda segue la lingua della frase da confermare, se è in arabo; altrimenti quella dei menu.</summary>
	public static string Speech(string why)
	{
		return Tongue.Rtl(why) ? "ar" : Tongue.Now;
	}

	/// <summary>Riscrive i testi dopo un cambio di lingua.</summary>
	public void Reword()
	{
		Translate.Apply(this);
		Show(_state, _mic);
	}

	public void AskFor(string why, string hint)
	{
		_asking = true;
		string lang = Speech(why);
		Card(Tongue.In(lang, "{0}. Procedo?", why.TrimEnd('.', '?', '؟', '。', '？')), warn: true, Tongue.In(lang, "Sì, procedi"), () => Answered?.Invoke(obj: true), Tongue.In(lang, "No, fermati"), () => Answered?.Invoke(obj: false));
		CloseBtn.Visibility = Visibility.Collapsed;
		AskHint(hint);
		Raise();
	}

	private void Card(string t, bool warn, string? first, Action? firstDo, string? second, Action? secondDo)
	{
		_noted = false;
		LineText.Text = t;
		Bubble.FlowDirection = Translate.Way(t);
		SayText.Visibility = Visibility.Collapsed;
		WarnDot.Visibility = (warn ? Visibility.Visible : Visibility.Collapsed);
		CloseBtn.Visibility = Visibility.Visible;
		FirstBtn.Content = first;
		SecondBtn.Content = second;
		_first = firstDo;
		_second = secondDo;
		FirstBtn.Visibility = ((first == null) ? Visibility.Collapsed : Visibility.Visible);
		SecondBtn.Visibility = ((second == null) ? Visibility.Collapsed : Visibility.Visible);
		Choices.Visibility = ((first == null && second == null) ? Visibility.Collapsed : Visibility.Visible);
		Bubble.Visibility = Visibility.Visible;
	}

	public void SetLevel(double v)
	{
		double num = Math.Clamp(v, 0.0, 1.0);
		HaloSize.ScaleX = (HaloSize.ScaleY = 0.85 + 0.3 * num);
		Halo.Opacity = ((num < 0.02) ? 0.0 : (0.25 + 0.5 * num));
	}

	public void FocusInput()
	{
		_over = true;
		Arrange();
		Activate();
		Input.Focus();
		Hover(1000.0);
	}

	private void Hover(double ms)
	{
		_hover.Stop();
		_hover.Interval = TimeSpan.FromMilliseconds(ms);
		_hover.Start();
	}

	/// <summary>Guarda dov'è davvero il mouse: gli eventi di uscita possono perdersi mentre SkyTech usa il puntatore.</summary>
	private bool OnPill()
	{
		if (!IsVisible || !Native.GetCursorPos(out Native.POINT p))
		{
			return false;
		}
		Point q = Pill.PointFromScreen(new Point(p.X, p.Y));
		return q.X >= -4.0 && q.Y >= -8.0 && q.X <= Pill.ActualWidth + 4.0 && q.Y <= Pill.ActualHeight + 6.0;
	}

	private double Measure(string t)
	{
		TextBlock probe = new TextBlock
		{
			Text = t,
			FontSize = StateText.FontSize,
			FontWeight = StateText.FontWeight,
			FontFamily = StateText.FontFamily
		};
		probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
		return probe.DesiredSize.Width;
	}

	private void Arrange()
	{
		bool idle = _state == AgentState.Fermo;
		bool typing = Input.IsKeyboardFocusWithin || Input.Text.Length > 0;
		bool open = typing || (_over && (idle || _state == AgentState.Ascolto));
		string text = ((_line.Length > 0) ? _line : Label(_state, _mic));
		Hint.Text = ((_line.Length > 0) ? _line : (idle ? _rest : Tongue.Of("Scrivi, oppure parla")));
		Hint.FlowDirection = Translate.Way(Hint.Text);
		if (Input.Text.Length == 0)
		{
			Input.FlowDirection = Hint.FlowDirection;
		}
		InputRow.Visibility = (open ? Visibility.Visible : Visibility.Collapsed);
		StateText.Visibility = (open ? Visibility.Collapsed : Visibility.Visible);
		if (text.Length > 0)
		{
			StateText.Text = text;
			StateText.FlowDirection = Translate.Way(text);
		}
		GearBtn.Visibility = (HideBtn.Visibility = ((open && idle) ? Visibility.Visible : Visibility.Collapsed));
		Widen(open ? InputWidth : ((text.Length > 0) ? Math.Ceiling(Measure(text)) + 14.0 : 0.0));
	}

	private void Widen(double w)
	{
		if (w == _wide)
		{
			return;
		}
		_wide = w;
		if (!SystemParameters.ClientAreaAnimation)
		{
			Middle.BeginAnimation(WidthProperty, null);
			Middle.Width = w;
			return;
		}
		Middle.BeginAnimation(WidthProperty, new DoubleAnimation(w, TimeSpan.FromMilliseconds(170.0))
		{
			EasingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			}
		});
	}

	private void InputKey(object o, KeyEventArgs e)
	{
		if (e.Key == Key.Return && !string.IsNullOrWhiteSpace(Input.Text))
		{
			string obj = Input.Text.Trim();
			Input.Clear();
			e.Handled = true;
			System.Windows.Input.Keyboard.ClearFocus();
			_over = false;
			_noted = false;
			Arrange();
			Said?.Invoke(obj);
		}
		else if (e.Key == Key.Escape && _state == AgentState.Fermo)
		{
			Input.Clear();
			System.Windows.Input.Keyboard.ClearFocus();
			_over = false;
			Arrange();
		}
	}

	private void Press(object o, MouseButtonEventArgs e)
	{
		_down = e.GetPosition(this);
	}

	private void Drag(object o, MouseEventArgs e)
	{
		if (_down is not Point from || e.LeftButton != MouseButtonState.Pressed)
		{
			return;
		}
		Vector v = e.GetPosition(this) - from;
		if (Math.Abs(v.X) + Math.Abs(v.Y) > 5.0)
		{
			_down = null;
			DragMove();
		}
	}

	private void Release(object o, MouseButtonEventArgs e)
	{
		bool click = _down != null;
		_down = null;
		if (click && o == Pill && (Orb.IsMouseOver || Middle.IsMouseOver))
		{
			FocusInput();
		}
	}

	private void ToggleMic(object o, RoutedEventArgs e)
	{
		MicToggled?.Invoke();
	}

	private void OpenSettings(object o, RoutedEventArgs e)
	{
		SettingsAsked?.Invoke();
	}

	private void HidePanel(object o, RoutedEventArgs e)
	{
		_over = false;
		Rest();
		Hide();
	}

	private void ContinueWork(object o, RoutedEventArgs e)
	{
		ContinueAsked?.Invoke();
	}

	private void StopWork(object o, RoutedEventArgs e)
	{
		StopAsked?.Invoke();
	}

	private void CloseBubble(object o, RoutedEventArgs e)
	{
		_noted = false;
		Rest();
	}

	private void First(object o, RoutedEventArgs e)
	{
		Choose(_first);
	}

	private void Second(object o, RoutedEventArgs e)
	{
		Choose(_second);
	}

	private void Choose(Action? a)
	{
		if (!_asking)
		{
			Rest();
		}
		a?.Invoke();
	}
}
