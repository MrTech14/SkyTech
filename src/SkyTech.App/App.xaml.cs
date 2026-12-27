using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using SkyTech.Core;

namespace SkyTech.App;

public partial class App : System.Windows.Application
{
	private Mutex? _single;

	private Settings _s = new Settings();

	private Panel _panel;

	private Overlay? _overlay;

	private Watcher _watch;

	private NotifyIcon? _tray;

	private Agent? _agent;

	private Mic? _mic;

	private Voice? _voice;

	private bool _micWanted;

	private bool _busy;

	private bool _newReply = true;

	private string _reply = "";

	private string _heard = "";

	private bool _hearing;

	private string _pending = "";

	private long _workAt;

	private WinDesktop? _hands;

	/// <summary>Lingua con cui sono scritti ora pannello e menu.</summary>
	private string _worded = "";

	private readonly DispatcherTimer _calm = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1.6)
	};

	private static string? TestEndpoint
	{
		get
		{
			string environmentVariable = Environment.GetEnvironmentVariable("SKYTECH_ENDPOINT");
			if (environmentVariable == null || environmentVariable.Length <= 0)
			{
				return null;
			}
			return environmentVariable;
		}
	}

	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);
		_single = new Mutex(initiallyOwned: true, "SkyTech.App.Single", out var createdNew);
		if (!createdNew)
		{
			Shutdown();
			return;
		}
		DispatcherUnhandledException += (object _, DispatcherUnhandledExceptionEventArgs x) =>
		{
			Store.Log("errore: " + x.Exception);
			x.Handled = true;
			_panel?.Problem(Tongue.Of("Qualcosa è andato storto: {0}", x.Exception.Message));
		};
		_s = Store.Load();
		Apps.Installed();
		Tongue.Now = _s.Ui;
		_panel = new Panel
		{
			Title = _s.Name
		};
		// Un Alt+F4 di troppo lo chiudeva, e SkyTech non ripartiva più. All'uscita dall'app si chiude comunque.
		_panel.Closing += (object? _, System.ComponentModel.CancelEventArgs x) => x.Cancel = true;
		_panel.Said += (string t) =>
		{
			Say(t);
		};
		_panel.MicToggled += ToggleMic;
		_panel.StopAsked += () =>
		{
			Stop();
		};
		_panel.ContinueAsked += () =>
		{
			_agent?.Continue();
		};
		_panel.SettingsAsked += () => Settings();
		_panel.Answered += (bool y) =>
		{
			_agent?.Answer(y);
		};
		_calm.Tick += (object? _, EventArgs _) =>
		{
			_calm.Stop();
			if (_agent != null)
			{
				_panel.Show(_agent.State, _mic != null);
			}
		};
		Watch();
		Tray();
		_worded = _s.Ui;
		_panel.RestHint = RestHint();
		_panel.Line(Idle(), 5.0);
		_panel.Show();
		Initiative();
		Microsoft.Win32.SystemEvents.PowerModeChanged += (object _, Microsoft.Win32.PowerModeChangedEventArgs x) =>
		{
			if (x.Mode == Microsoft.Win32.PowerModes.Resume)
			{
				// Dopo la sospensione microfono e casse sono scollegati: si riaprono.
				Ui(() =>
				{
					if (_mic != null)
					{
						MicOff();
						MicOn();
					}
				});
			}
		};
		if (!_s.DetailAsked && Key().Length > 0)
		{
			_s.DetailAsked = true;
			Store.Save(_s);
			_panel.Problem(Tongue.Of("Vuoi che scriva nel diario anche le frasi e i passi? Serve a trovare gli errori. Resta sul tuo PC."), Tongue.Of("Sì"), () =>
			{
				_s.Detail = true;
				Store.Save(_s);
			}, Tongue.Of("No"), null);
		}
		if (Key().Length == 0)
		{
			Dispatcher.BeginInvoke(new Action(() => Settings()), DispatcherPriority.ApplicationIdle);
		}
	}

	private string Key()
	{
		if (TestEndpoint == null)
		{
			if (_s.Provider == Provider.Local)
			{
				return (_s.LocalModel.Length > 0) ? "locale" : "";
			}
			if (_s.Provider == Provider.Other && _s.OtherKeyProtected.Length == 0 && Uri.TryCreate(_s.OtherAddress, UriKind.Absolute, out Uri? home) && home.IsLoopback)
			{
				// Un modello sul proprio PC non ha chiave.
				return "locale";
			}
			return Store.Reveal(_s.Provider switch
			{
				Provider.OpenAI => _s.OpenAIKeyProtected,
				Provider.Claude => _s.ClaudeKeyProtected,
				Provider.Other => _s.OtherKeyProtected,
				_ => _s.GeminiKeyProtected
			});
		}
		return "prova";
	}

	private string Idle()
	{
		return Tongue.Of("{0} per iniziare", Pretty(_s.Hotkey));
	}

	private string RestHint()
	{
		return Tongue.Of(_s.GuideOnly ? "Chiedimi dove cliccare" : "Scrivi cosa fare");
	}

	private static string Pretty(string h)
	{
		return string.Join("+", from k in h.Split('+')
			select (!(k == "space")) ? (char.ToUpper(k[0]) + k.Substring(1, k.Length - 1)) : Tongue.Of("Spazio"));
	}

	private void Ui(Action a)
	{
		Dispatcher.BeginInvoke(a);
	}

	private void Watch()
	{
		_watch = new Watcher(_s.Hotkey)
		{
			ClicksOnly = _s.OwnPointer
		};
		_watch.HotkeyReady += (bool ok) =>
		{
			if (!ok)
			{
				Ui(() =>
				{
					_panel.Problem(Tongue.Of("{0} è già usata da un'altra app. Scegli un'altra scorciatoia.", Pretty(_s.Hotkey)), Tongue.Of("Impostazioni"), () => Settings());
				});
			}
		};
		_watch.Hotkey += () =>
		{
			Ui(() =>
			{
				if (_agent == null)
				{
					Start(_s.StartWithMic);
				}
				else
				{
					Stop();
				}
			});
		};
		_watch.DoubleEsc += () =>
		{
			_agent?.Stop();
		};
		_watch.UserMoved += () =>
		{
			if (Environment.TickCount64 - Interlocked.Read(in _workAt) > 450)
			{
				_agent?.Pause();
			}
		};
	}

	private void Tray()
	{
		try
		{
			ContextMenuStrip contextMenuStrip = new ContextMenuStrip
			{
				RightToLeft = (Tongue.RightToLeft ? RightToLeft.Yes : RightToLeft.No)
			};
			contextMenuStrip.Items.Add(Tongue.Of("Apri"), null, (object? _, EventArgs _) =>
			{
				Ui(Reveal);
			});
			contextMenuStrip.Items.Add(Tongue.Of("Compiti"), null, (object? _, EventArgs _) =>
			{
				Ui(ShowTasks);
			});
			contextMenuStrip.Items.Add(Tongue.Of("Impostazioni"), null, (object? _, EventArgs _) =>
			{
				Ui(() => Settings());
			});
			contextMenuStrip.Items.Add(Tongue.Of("Esci"), null, (object? _, EventArgs _) =>
			{
				Ui(Quit);
			});
			_tray = new NotifyIcon
			{
				Icon = new Icon(System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/skytech.ico")).Stream, SystemInformation.SmallIconSize),
				Text = _s.Name,
				ContextMenuStrip = contextMenuStrip,
				Visible = true
			};
			_tray.MouseClick += (object? _, MouseEventArgs x) =>
			{
				if (x.Button == MouseButtons.Left)
				{
					Ui(Reveal);
				}
			};
		}
		catch (Exception ex)
		{
			Store.Log("icona: " + ex.Message);
		}
	}

	private void Reveal()
	{
		_panel.Show();
		_panel.FocusInput();
	}

	private void Settings(Provider? start = null)
	{
		if (_busy)
		{
			return;
		}
		if (_agent != null)
		{
			Stop();
		}
		_busy = true;
		try
		{
			bool saved = new SettingsWindow(_s, start).ShowDialog() == true;
			bool other = _worded != _s.Ui;
			Tongue.Now = _s.Ui;
			if (other)
			{
				_worded = _s.Ui;
				_panel.Reword();
				if (_tray != null)
				{
					_tray.Visible = false;
					_tray.Dispose();
					Tray();
				}
			}
			if (saved)
			{
				_hands = null;
				_watch.Close();
				Watch();
				_panel.Title = _s.Name;
				if (_tray != null)
				{
					_tray.Text = _s.Name;
				}
				_panel.RestHint = RestHint();
				_panel.Line(Idle(), 5.0);
			}
		}
		finally
		{
			_busy = false;
		}
	}

	private async void Start(bool mic)
	{
		if (_agent != null || _busy)
		{
			return;
		}
		string key = Key();
		if (key.Length == 0)
		{
			Settings();
			key = Key();
			if (key.Length == 0)
			{
				_pending = "";
				_panel.Line(Idle(), 5.0);
				return;
			}
		}
		_micWanted = mic;
		_reply = "";
		_panel.Show();
		_panel.Line("");
		WinDesktop winDesktop = new WinDesktop(_s.Speed, _s.OwnPointer)
		{
			ClearPath = _panel.LetThrough
		};
		if (_overlay == null)
		{
			_overlay = new Overlay(winDesktop.Screen);
			_overlay.Show();
		}
		winDesktop.OnDraw = (IReadOnlyList<Mark> m) =>
		{
			Ui(() =>
			{
				_overlay.Draw(m);
			});
		};
		winDesktop.OnClear = () =>
		{
			Ui(_overlay.Clear);
		};
		winDesktop.OnPointer = (int x, int y) =>
		{
			Ui(() =>
			{
				_overlay.Pointer(x, y, _s.OwnPointer);
			});
		};
		winDesktop.OnOutline = (int x, int y, int w, int h) =>
		{
			Ui(() =>
			{
				_overlay.Outline(x, y, w, h);
			});
		};
		string testEndpoint = TestEndpoint;
		Uri ep = ((testEndpoint != null) ? new Uri(testEndpoint) : null);
		Service? service = _s.Provider switch
		{
			Provider.Claude => Services.Claude,
			Provider.Other => new Service("", _s.OtherAddress),
			Provider.Local => Local.Service,
			_ => null
		};
		Brain? brain = (ep == null) ? new Brain(_s, key, null, Store.Log, service, Ears.For(_s, key, Store.Reveal(_s.GeminiKeyProtected), Store.Reveal(_s.OpenAIKeyProtected)), (_s.Provider is not (Provider.Claude or Provider.Local) && Store.Reveal(_s.ClaudeKeyProtected) is { Length: > 0 } claude) ? new Adviser(Services.Claude, claude, _s.ClaudeThinker) : null) : null;
		LiveClient Connect(string? resume)
		{
			if (service != null)
			{
				return new TurnLive(_s, service, key, _s.Provider switch
				{
					Provider.Claude => _s.ClaudeModel,
					Provider.Local => Local.Mine,
					_ => _s.OtherModel
				}, (brain != null && brain.Hears) ? brain.ListenAsync : null, Speech.SayAsync, (string model) =>
				{
					_s.OtherModel = model;
					Store.Save(_s);
				}, wake: (_s.Provider == Provider.Local) ? Ollama.ReadyAsync : null);
			}
			return (_s.Provider == Provider.OpenAI) ? new OpenAILive(_s, key, ep) : new GeminiLive(_s, key, resume, ep);
		}
		Agent a = (_agent = new Agent(_s, winDesktop, Connect, Store.Log, brain));
		a.Schedule = Schedule;
		a.Told += (string t) =>
		{
			Ui(() =>
			{
				_s.Earlier = t;
				_panel.Note(t);
				if (_job != null)
				{
					Notify(t);
				}
			});
		};
		a.StateChanged += (AgentState s) =>
		{
			if (s == AgentState.Lavoro)
			{
				Interlocked.Exchange(ref _workAt, Environment.TickCount64);
			}
			Ui(() =>
			{
				if (_agent == a)
				{
					// Tra un'azione e l'altra passa circa un secondo: la pillola non deve cambiare scritta ogni volta.
					_calm.Stop();
					if (s == AgentState.Ascolto && _panel.State == AgentState.Lavoro)
					{
						_calm.Start();
					}
					else
					{
						_panel.Show(s, _mic != null);
					}
					if (s == AgentState.Ascolto && _pending.Length > 0)
					{
						string pending = _pending;
						_pending = "";
						a.Say(pending);
					}
					if (s == AgentState.Ascolto && _micWanted && _mic == null)
					{
						MicOn();
					}
				}
			});
		};
		a.UserText += (string t) =>
		{
			Ui(() =>
			{
				// Tutta la frase, non solo l'ultimo pezzo: così si vede subito se ha capito male.
				if (!_hearing)
				{
					_heard = "";
					_hearing = true;
				}
				_heard += t;
				_panel.Line(_heard.Trim());
				_newReply = true;
			});
		};
		a.ReplyText += (string t) =>
		{
			Ui(() =>
			{
				_hearing = false;
				if (_newReply)
				{
					_reply = "";
					_newReply = false;
				}
				_reply += t;
				_panel.Line(_reply.Trim());
			});
		};
		a.PartDone += () =>
		{
			Ui(() =>
			{
				_newReply = true;
			});
		};
		a.TurnDone += () =>
		{
			Ui(() =>
			{
				_newReply = true;
			});
		};
		a.Finished += (string summary, bool needsUser) =>
		{
			Ui(() =>
			{
				if (_agent == a)
				{
					_calm.Stop();
					_panel.Show(a.State, _mic != null);
					// Un compito fatto da solo, senza niente da dire, non disturba.
					_panel.Line((summary.Length > 0 || _job != null) ? summary : Tongue.Of("Fatto"), needsUser ? 0.0 : 6.0);
					if (_job != null)
					{
						JobDone(a, needsUser);
					}
					_newReply = true;
				}
			});
		};
		a.Doing += (string t) =>
		{
			Ui(() =>
			{
				_hearing = false;
				_panel.Line(t);
				_newReply = true;
			});
		};
		string why = "";
		a.ConfirmAsked += (string w) =>
		{
			Ui(() =>
			{
				_panel.Show();
				why = w;
				bool voice = _mic != null && a.CanHear;
				_panel.AskFor(w, voice ? SayHint(w) : "");
			});
		};
		a.Unclear += (string said) =>
		{
			Ui(() =>
			{
				_panel.AskHint(((said.Length > 0) ? Tongue.In(Panel.Speech(why), "Ho sentito «{0}». ", said) : Tongue.In(Panel.Speech(why), "Non ho capito. ")) + SayHint(why));
			});
		};
		a.Remembered += () =>
		{
			Store.Save(_s);
		};
		a.Hush += () =>
		{
			_voice?.Hush();
		};
		a.ReplyAudio += (byte[] b) =>
		{
			_voice?.Play(b);
		};
		a.Ended += (string end) =>
		{
			Ui(() =>
			{
				Closed(a, end);
			});
		};
		_watch.Armed = true;
		if (_s.SpeakReplies)
		{
			try
			{
				_voice = new Voice();
			}
			catch (Exception ex)
			{
				Store.Log("casse: " + ex.Message);
			}
		}
		try
		{
			Task open = a.StartAsync();
			if (_micWanted && _mic == null)
			{
				// Si può parlare subito: ciò che si dice mentre si collega arriva appena è pronto.
				MicOn();
			}
			await open;
		}
		catch (Exception ex2)
		{
			Store.Log("avvio: " + ex2.Message);
			Closed(a, Agent.Explain(ex2.Message));
			await a.DisposeAsync();
		}
	}

	private async void Say(string t)
	{
		bool flag = !_s.GuideOnly;
		if (flag)
		{
			AgentState? agentState = _agent?.State;
			bool flag2 = ((!agentState.HasValue || agentState == AgentState.Ascolto) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			Step quick = Instant.Parse(t);
			if ((object)quick != null)
			{
				Stopwatch clock = Stopwatch.StartNew();
				_panel.Line(t);
				if (_hands == null)
				{
					_hands = new WinDesktop(_s.Speed, _s.OwnPointer)
					{
						ClearPath = _panel.LetThrough
					};
				}
				if (await Task.Run(() => Instant.TryAsync(quick, _hands, CancellationToken.None)))
				{
					Store.Log($"immediato in {clock.ElapsedMilliseconds} ms");
					_panel.Line(Tongue.Of("Fatto"), 2.5);
					return;
				}
			}
		}
		if (_agent == null)
		{
			_pending = t;
			Start(mic: false);
			_panel.Line(t);
		}
		else if (_agent.State == AgentState.Collegamento)
		{
			_pending = t;
		}
		else
		{
			_panel.Line(t);
			_newReply = true;
			_agent.Say(t);
		}
	}

	private void ToggleMic()
	{
		if (_agent == null)
		{
			Start(mic: true);
			return;
		}
		if (_mic == null)
		{
			_micWanted = true;
			MicOn();
		}
		else
		{
			_micWanted = false;
			MicOff();
			_agent.MicPaused();
		}
		_panel.Show(_agent.State, _mic != null);
	}

	private void MicOn()
	{
		Agent a = _agent;
		if (a == null)
		{
			return;
		}
		if (_s.Provider == Provider.Local && !a.CanHear)
		{
			_micWanted = false;
			_panel.Problem(Tongue.Of("Su questo PC la voce non è pronta: aggiorna Ollama e premi di nuovo Prepara. Intanto puoi scrivere."), Tongue.Of("Impostazioni"), () => Settings());
			return;
		}
		if (_s.Provider is Provider.Claude or Provider.Other && !a.CanHear)
		{
			_micWanted = false;
			_panel.Problem(Tongue.Of("Per parlargli serve anche una chiave Gemini, che è gratuita. Intanto puoi scrivere."), Tongue.Of("Impostazioni"), () => Settings(Provider.Gemini));
			return;
		}
		try
		{
			_mic = new Mic(a.MicRate)
			{
				Gate = () => _voice?.Speaking ?? false
			};
			_mic.Data += (byte[] b) =>
			{
				a.Audio(b);
			};
			_mic.Level += (double v) =>
			{
				Ui(() =>
				{
					_panel.SetLevel((_mic == null) ? 0.0 : v);
				});
			};
			_panel.Show(a.State, mic: true);
		}
		catch (Exception ex)
		{
			Store.Log("microfono: " + ex.Message);
			_mic = null;
			_micWanted = false;
			_panel.Line(Tongue.Of("Nessun microfono: scrivimi pure"), 6.0);
		}
	}

	private void MicOff()
	{
		_mic?.Dispose();
		_mic = null;
		_panel.SetLevel(0.0);
	}

	private void Stop()
	{
		_agent?.Stop();
	}

	private void Closed(Agent a, string why)
	{
		if (_agent == a)
		{
			_agent = null;
			_job = null;
			_calm.Stop();
			_watch.Armed = false;
			_pending = "";
			MicOff();
			_voice?.Dispose();
			_voice = null;
			_overlay?.Clear();
			_panel.Show(AgentState.Fermo, mic: false);
			Explain(why);
		}
	}

	private static string SayHint(string why)
	{
		return Tongue.In(Panel.Speech(why), Consent.Heavy(why) ? "Dì «procedi» oppure «no»." : "Dì «sì» oppure «no».");
	}

	private void Explain(string why)
	{
		switch (why)
		{
		case "":
			_panel.Rest();
			break;
		case Agent.IdleText:
			_panel.Line(Tongue.Of(why), 5.0);
			break;
		case var _ when _s.Provider == Provider.Local:
			_panel.Problem(Tongue.Of("L'intelligenza artificiale di questo PC non risponde. Apri le impostazioni e premi Prepara."), Tongue.Of("Impostazioni"), () => Settings());
			break;
		case Agent.QuotaText when _s.Provider == Provider.OpenAI:
			_panel.Problem(Tongue.Of("La chiave OpenAI non ha credito. L'abbonamento a ChatGPT non vale per l'API: puoi ricaricare su OpenAI oppure usare Gemini, che ha un piano gratuito."), Tongue.Of("Usa Gemini"), () => Settings(Provider.Gemini), Tongue.Of("Ricarica OpenAI"), () => Web("https://platform.openai.com/settings/organization/billing/overview"));
			break;
		case Agent.QuotaText:
			_panel.Problem(Tongue.Of("Hai raggiunto il limite della chiave Gemini. Il piano gratuito si rinnova ogni giorno: riprova più tardi."), Tongue.Of("Vedi i limiti"), () => Web("https://aistudio.google.com/usage"));
			break;
		case Agent.KeyText:
		case Agent.ModelText:
			_panel.Problem(Tongue.Of(why), Tongue.Of("Impostazioni"), () => Settings());
			break;
		default:
			_panel.Problem(Tongue.Of(why));
			break;
		}
	}

	private static void Web(string url)
	{
		Process.Start(new ProcessStartInfo(url)
		{
			UseShellExecute = true
		});
	}

	private void Quit()
	{
		Stop();
		_watch.Close();
		if (_tray != null)
		{
			_tray.Visible = false;
			_tray.Dispose();
		}
		Shutdown();
	}
}
