using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace SkyTech.Core;

public sealed class Agent(Settings settings, IDesktop desktop, Func<string?, LiveClient> connect, Action<string>? log = null, Brain? brain = null) : IAsyncDisposable
{
	private readonly CancellationTokenSource _life = new CancellationTokenSource();

	private readonly Channel<ToolCall> _calls = Channel.CreateUnbounded<ToolCall>(new UnboundedChannelOptions
	{
		SingleReader = true
	});

	private readonly HashSet<string> _cancelled = new HashSet<string>();

	private readonly Lock _gate = new Lock();

	private LiveClient? _live;

	private CancellationTokenSource? _work;

	private string? _workId;

	private IReadOnlyList<UiElement> _elements = Array.Empty<UiElement>();

	private (int W, int H) _space = (W: 1000, H: 1000);

	private ulong _lastHash;

	private long _lastFrameAt;

	private long _userAt;

	private long _activity = Stopwatch.GetTimestamp();

	private bool _paused;

	private bool _reconnecting;

	private bool _started;

	private int _retries;

	private TaskCompletionSource<bool>? _confirm;

	private volatile Ear _ear;

	private string _why = "";

	private string _said = "";

	/// <summary>Sentita una risposta che non è né un sì né un no chiaro (vuota se non si è capita).</summary>
	public event Action<string>? Unclear;

	private int _ended;

	private readonly Dictionary<string, CancellationTokenSource> _aside = new Dictionary<string, CancellationTokenSource>();

	private int _inFlight;

	private int _acts;

	private int _nudges;

	private int _turn;

	private bool _closed;

	private bool _newReply = true;

	private string _reply = "";

	private string _ask = "";

	private int _request;

	private bool _planned;

	private volatile string _plan;

	private string _typed = "";

	private readonly HashSet<(int, string, string)> _sent = new HashSet<(int, string, string)>();

	/// <summary>Tipi di conferma già dati in questa richiesta: i passi che ne fanno parte non richiedono un altro sì.</summary>
	private readonly Dictionary<string, long> _granted = new Dictionary<string, long>();

	/// <summary>Ultimo testo scritto in un terminale e non ancora eseguito.</summary>
	private string _shell = "";

	/// <summary>Conversazione a cui invierà uno dei prossimi passi dello stesso act.</summary>
	private string? _ahead;

	private (string To, Task<(string Stop, bool Sure)> Check)? _early;

	// Comandi a voce eseguiti subito da SkyTech, senza aspettare il modello.
	private string _phrase = "";

	private long _phraseAt;

	private int _phraseNo;

	/// <summary>Chi si è preso la frase: 0 nessuno, 1 SkyTech, 2 il modello. Così non si fa due volte.</summary>
	private int _claimed;

	private Task _instant = Task.CompletedTask;

	private (Step Step, string Phrase)? _did;

	/// <summary>Vero se il modello sa già che cosa ha fatto SkyTech da solo.</summary>
	private bool _told;

	/// <summary>Ultimi passi fatti dal modello: la trascrizione a volte arriva dopo, e il comando partirebbe due volte.</summary>
	private (List<Step> Steps, long At) _last = (new List<Step>(), 0L);

	/// <summary>Interruttori già premuti in questa richiesta: premerli ancora annullerebbe ciò che è stato fatto.</summary>
	private readonly Dictionary<string, long> _switched = new Dictionary<string, long>();

	/// <summary>Che cosa hanno fatto lettore e volume nell'ultimo act: va detto al modello, sullo schermo non si vede.</summary>
	private string _note = "";

	/// <summary>Vero se l'ultimo passo ha regolato lettore o volume: con quello la richiesta di solito è finita.</summary>
	private bool _settled;

	/// <summary>Come deve restare il lettore a fine richiesta. Un clic di troppo sul video lo cambierebbe.</summary>
	private bool? _want;

	/// <summary>Ultimo comando eseguito al volo, per "ancora" e "di più".</summary>
	private (Step? Step, long At) _quick;

	/// <summary>Nome del campo in cui è stato scritto il messaggio: spesso contiene quello della persona.</summary>
	private string _field = "";

	/// <summary>Che cosa è stato fatto in questa richiesta: serve a chi pianifica e a chi controlla.</summary>
	private readonly List<string> _trace = new List<string>();

	/// <summary>Azioni di fila senza effetto.</summary>
	private int _stuck;

	/// <summary>Vero se dall'ultimo elenco degli elementi non è ancora cambiato niente.</summary>
	private bool _fresh;

	private long _listedAt;

	/// <summary>Ultimo sito aperto in questa richiesta.</summary>
	private string _site = "";

	/// <summary>Ultima pagina aperta in questa richiesta.</summary>
	private string _page = "";

	/// <summary>Schede e finestre chiuse in questa richiesta.</summary>
	private int _shut;

	private long _voiceAt;

	private Talk? _talk;

	private readonly Lock _sound = new Lock();

	/// <summary>Ciò che la persona dice mentre SkyTech si sta ancora collegando.</summary>
	private readonly Queue<byte[]> _waiting = new Queue<byte[]>();

	/// <summary>Elementi sullo schermo quando la persona ha cominciato a parlare.</summary>
	private Task<IReadOnlyList<UiElement>>? _names;

	private const int LongRequest = 7;

	private const int MaxNudges = 3;

	private const string Nudge = "[automatic check, not the user] Look at the screen now. Is the user's whole request finished? If anything is missing, continue immediately with act, but never repeat something already done: no message, order or form twice, and never press again play, pause, mute or any other on/off switch. If it is finished, call done with status complete. If only the user can go on, call done with status needs_user.";

	private const string GoOn = "[automatic check, not the user] No permission is needed: the request itself is the permission. Go on now with act, without asking. SkyTech asks the user by itself before paying, deleting or shutting down. If nothing is left to do, call done.";

	public AgentState State { get; private set; }

	public int MicRate => _live?.MicRate ?? 16000;

	public event Action<AgentState>? StateChanged;

	public event Action<string>? UserText;

	public event Action<string>? ReplyText;

	public event Action? PartDone;

	public event Action? TurnDone;

	/// <summary>Richiesta chiusa: testo breve e, se serve la persona, vero.</summary>
	public event Action<string, bool>? Finished;

	/// <summary>Testo lungo da lasciare sullo schermo.</summary>
	public event Action<string>? Told;

	/// <summary>Promemoria e compiti programmati: riceve la richiesta del modello e risponde.</summary>
	public Func<JsonObject, string>? Schedule { get; set; }

	public event Action<byte[]>? ReplyAudio;

	public event Action? Hush;

	public event Action<string>? Doing;

	public event Action<string>? ConfirmAsked;

	public event Action? ConfirmClosed;

	public event Action<string>? Ended;

	public event Action? Remembered;

	public async Task StartAsync()
	{
		Set(AgentState.Collegamento);
		await OpenAsync(null);
		Task.Run((Func<Task?>)FrameLoop);
		Task.Run((Func<Task?>)WorkLoop);
	}

	private async Task OpenAsync(string? resume)
	{
		LiveClient c = connect(resume);
		c.Ready += () =>
		{
			_retries = 0;
			if (!_started)
			{
				Push(Snap(), force: true);
			}
			using (_sound.EnterScope())
			{
				_started = true;
				_reconnecting = false;
				while (_waiting.TryDequeue(out byte[]? said))
				{
					Pass(said);
				}
			}
			if (State == AgentState.Collegamento)
			{
				Set(AgentState.Ascolto);
			}
		};
		c.Called += (ToolCall x) =>
		{
			Touch();
			Mark(ref _userAt, "prima azione dopo la richiesta");
			if (x.Name == "act")
			{
				Interlocked.CompareExchange(ref _claimed, 2, 0);
				Mark(ref _voiceAt, "prima azione da quando hai smesso di parlare");
			}
			Interlocked.Increment(ref _turn);
			Interlocked.Increment(ref _inFlight);
			if (x.Name == "act")
			{
				_closed = false;
				if (!_planned && Words(_ask) >= LongRequest)
				{
					// Il piano veloce serve subito; quello del modello forte arriva dopo e lo sostituisce.
					PlanAsync(_ask, "just started", quick: true);
					PlanAsync(_ask, "just started", quick: false);
				}
			}
			if (x.Name == "find")
			{
				Task.Run(() => AsideAsync(x));
			}
			else
			{
				_calls.Writer.TryWrite(x);
			}
		};
		c.CallsCancelled += (IReadOnlyList<string> ids) =>
		{
			using (_gate.EnterScope())
			{
				foreach (string id in ids)
				{
					if (_aside.TryGetValue(id, out CancellationTokenSource aside))
					{
						aside.Cancel();
						continue;
					}
					_cancelled.Add(id);
					if (id == _workId)
					{
						_work?.Cancel();
					}
				}
			}
			_confirm?.TrySetResult(result: false);
		};
		c.UserText += (string t) =>
		{
			Touch();
			_userAt = Stopwatch.GetTimestamp();
			if (Instant.IsStop(t))
			{
				Pause();
			}
			else if (_paused && t.Trim().Length > 2)
			{
				Resume();
			}
			NewRequest(t);
			UserText?.Invoke(t);
			Heard(t);
		};
		c.ReplyText += (string t) =>
		{
			Touch();
			if (_newReply)
			{
				_reply = "";
				_newReply = false;
			}
			_reply += t;
			ReplyText?.Invoke(t);
		};
		c.ReplyAudio += (byte[] b) =>
		{
			if (settings.SpeakReplies)
			{
				ReplyAudio?.Invoke(b);
			}
		};
		c.Interrupted += () =>
		{
			Hush?.Invoke();
		};
		c.SpeechStarted += () =>
		{
			Touch();
			Interlocked.Increment(ref _turn);
			if (!c.Streams)
			{
				Push(Snap(), force: true);
			}
		};
		c.PartDone += () =>
		{
			_newReply = true;
			PartDone?.Invoke();
		};
		c.TurnDone += () =>
		{
			_newReply = true;
			TurnDone?.Invoke();
			CheckDoneAsync(Interlocked.Increment(ref _turn));
		};
		c.Expiring += () =>
		{
			ReconnectAsync("rinnovo");
		};
		c.Closed += (string why) =>
		{
			if (c == _live)
			{
				ReconnectAsync(why);
			}
		};
		_live = c;
		try
		{
			await c.ConnectAsync(_life.Token);
		}
		catch (Exception) when (!_life.IsCancellationRequested && !_started)
		{
			await c.DisposeAsync();
			throw;
		}
	}

	private async Task ReconnectAsync(string why)
	{
		using (_gate.EnterScope())
		{
			if (_reconnecting || _life.IsCancellationRequested)
			{
				return;
			}
			_reconnecting = true;
		}
		log?.Invoke("connessione: " + why);
		if (!_started && settings.Reasons && Refused(why))
		{
			log?.Invoke("opzioni non accettate: riprovo senza");
			settings.PlainSetup = true;
			LiveClient first = _live;
			try
			{
				await OpenAsync(null);
				_reconnecting = false;
				await first.DisposeAsync();
			}
			catch (Exception ex)
			{
				End(Explain(ex.Message));
			}
			return;
		}
		string text = (_live as GeminiLive)?.ResumeHandle;
		if (!_started || text == null || ++_retries > 3)
		{
			End(Explain(why));
			return;
		}
		LiveClient old = _live;
		try
		{
			await OpenAsync(text);
			await old.DisposeAsync();
		}
		catch (Exception ex)
		{
			if (!_life.IsCancellationRequested)
			{
				End(Explain(ex.Message));
			}
		}
	}

	public const string QuotaText = "La chiave API non ha più credito o ha raggiunto il limite di utilizzo.";

	public const string RateText = "Troppe richieste in poco tempo. Aspetta un minuto e riprova.";

	public const string KeyText = "La chiave API non è valida. Controllala nelle impostazioni.";

	public const string ModelText = "Il modello scelto non è disponibile per questa chiave. Cambialo nelle impostazioni.";

	public const string IdleText = "Sessione chiusa: non serviva più";

	private static bool Refused(string why)
	{
		string text = why.ToLowerInvariant();
		return text.Contains("thinking") || text.Contains("behavior") || text.Contains("reasoning") || text.Contains("invalid argument") || text.Contains("invalid_argument") || text.Contains("invalid json payload");
	}

	public static string Explain(string why)
	{
		string text = why.ToLowerInvariant();
		if (text.Contains("quota") || text.Contains("billing") || text.Contains("credit"))
		{
			return QuotaText;
		}
		if (text.Contains("rate limit") || text.Contains("rate_limit"))
		{
			return RateText;
		}
		if (text.Contains("429"))
		{
			return QuotaText;
		}
		if (text.Contains("api key") || text.Contains("api_key") || text.Contains("401") || text.Contains("403"))
		{
			return KeyText;
		}
		if (text.Contains("not found") || text.Contains("404"))
		{
			return ModelText;
		}
		if (text.Contains("name or service") || text.Contains("no such host") || text.Contains("unable to connect") || text.Contains("host sconosciuto"))
		{
			return "Internet non risponde. Controlla la connessione.";
		}
		if (!string.IsNullOrWhiteSpace(why))
		{
			return Tongue.Of("La connessione si è chiusa: {0}", why);
		}
		return "La connessione si è chiusa.";
	}

	public void Audio(ReadOnlySpan<byte> pcm)
	{
		if (_confirm != null)
		{
			// Durante una conferma la voce non va al modello dal vivo: la prenderebbe per una nuova richiesta,
			// annullando l'azione in attesa o facendola partire due volte.
			_ear?.Feed(pcm);
			return;
		}
		using (_sound.EnterScope())
		{
			if (_started && !_reconnecting)
			{
				Pass(pcm);
				return;
			}
			_waiting.Enqueue(pcm.ToArray());
			if (_waiting.Count > 250)
			{
				_waiting.Dequeue();
			}
		}
	}

	private void Pass(ReadOnlySpan<byte> pcm)
	{
		_live?.SendAudio(pcm);
		_talk ??= new Talk(MicRate, (double)((settings.EndMs > 0) ? settings.EndMs : settings.PauseMs) / 1000.0, SpeechBegan, SpeechEnded);
		_talk.Feed(pcm);
		// Serve solo al diario: da quando la persona tace a quando succede qualcosa.
		double sum = 0.0;
		for (int i = 0; i + 1 < pcm.Length; i += 16)
		{
			short v = (short)(pcm[i] | (pcm[i + 1] << 8));
			sum += (double)v * (double)v;
		}
		if (Math.Sqrt(sum / (double)Math.Max(1, pcm.Length / 16)) > 700.0)
		{
			_voiceAt = Stopwatch.GetTimestamp();
		}
	}

	/// <summary>Mentre la persona parla si prepara già ciò che servirà: lo schermo di adesso e i nomi dei pulsanti.</summary>
	private void SpeechBegan()
	{
		_names = Task.Run(() => desktop.ElementsAsync(_life.Token));
		if (_live is { Streams: true })
		{
			Task.Run(() => Push(Snap(), force: false));
		}
	}

	private void SpeechEnded()
	{
		// "Apri…" e poi una pausa: manca il resto, si aspetta.
		if (settings.EndMs > 0 && !(Stopwatch.GetElapsedTime(_phraseAt) < TimeSpan.FromSeconds(1.5) && Instant.Hanging(_phrase)))
		{
			_live?.SpeechEnded();
		}
	}

	public void MicPaused()
	{
		if (_started && !_reconnecting)
		{
			_live?.MicPaused();
		}
	}

	public void Say(string text)
	{
		if (_started)
		{
			Touch();
			if (_confirm is TaskCompletionSource<bool> waiting)
			{
				// Scritto: ciò che non è un sì vale come un no, e il modello legge che cosa vuole la persona.
				bool yes = Consent.Read(text, heavy: false) == true;
				_said = yes ? "" : text;
				waiting.TrySetResult(yes);
				return;
			}
			_userAt = Stopwatch.GetTimestamp();
			_phrase = "";
			_did = null;
			if (_paused)
			{
				Resume();
			}
			Interlocked.Increment(ref _turn);
			NewRequest(text);
			Push(Snap(), force: true);
			_live?.SendText(text);
		}
	}

	/// <summary>Raccoglie la frase detta e, appena non arrivano altre parole, prova a eseguirla da sola.</summary>
	private void Heard(string t)
	{
		if (_phrase.Length == 0 || Stopwatch.GetElapsedTime(_phraseAt) > TimeSpan.FromSeconds(1.5))
		{
			_phrase = "";
			_did = null;
			Interlocked.Exchange(ref _claimed, 0);
			if (_voiceAt != 0)
			{
				log?.Invoke($"testo capito {(int)Stopwatch.GetElapsedTime(_voiceAt).TotalMilliseconds} ms dopo l'ultima parola");
			}
		}
		_phrase += t;
		_phraseAt = Stopwatch.GetTimestamp();
		InstantAsync(Interlocked.Increment(ref _phraseNo), _phrase);
	}

	private async Task InstantAsync(int n, string phrase)
	{
		if (settings.GuideOnly || _paused || _confirm != null || Asked(_reply))
		{
			return;
		}
		Step step = Instant.Spoken(phrase);
		if (step == null && _quick.Step != null && Stopwatch.GetElapsedTime(_quick.At) < TimeSpan.FromSeconds(30L) && Instant.Again(phrase))
		{
			step = _quick.Step;
		}
		UiElement named = (step == null || step.Do == "open") ? await CalledAsync(phrase) : null;
		if (step == null && named == null)
		{
			return;
		}
		step ??= Press(named);
		if (Stopwatch.GetElapsedTime(_last.At) < TimeSpan.FromSeconds(2.5) && _last.Steps.Any((Step x) => Repeats(x, step)))
		{
			return;
		}
		await Task.Delay(120);
		// Nel frattempo ha detto altro, oppure il modello è già partito.
		if (n != _phraseNo || _inFlight > 0 || _life.IsCancellationRequested || Interlocked.CompareExchange(ref _claimed, 1, 0) != 0)
		{
			return;
		}
		TaskCompletionSource running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		_instant = running.Task;
		Stopwatch clock = Stopwatch.StartNew();
		try
		{
			Doing?.Invoke(Describe(step.Do, step, desktop.Focused()));
			bool made = step.Do != "click" && await Task.Run(() => Instant.TryAsync(step, desktop, _life.Token, spoken: true));
			if (!made && named != null)
			{
				step = Press(named);
				made = await Task.Run(() => PressAsync(named, step, phrase));
			}
			if (made)
			{
				// Il modello deve vedere subito che cosa è cambiato.
				_lastFrameAt = 0L;
				_did = (step, phrase);
				_told = false;
				_closed |= step.Do is "media" or "volume";
				if (step.Do is "volume" or "scroll")
				{
					_quick = (step, Stopwatch.GetTimestamp());
				}
				_want = (step.Do == "media") ? (step.Text == "play") : _want;
				if (Switches.Of(step, desktop.Focused()) is string pressed)
				{
					_switched[pressed] = Environment.TickCount64;
				}
				Mark(ref _voiceAt, "subito, da quando hai smesso di parlare");
				log?.Invoke($"subito ({step.Do}) in {clock.ElapsedMilliseconds} ms");
			}
			else
			{
				Interlocked.CompareExchange(ref _claimed, 0, 1);
			}
		}
		catch (OperationCanceledException)
		{
		}
		finally
		{
			running.TrySetResult();
		}
	}

	private static Step Press(UiElement e)
	{
		return new Step { Do = "click", Name = e.Name };
	}

	/// <summary>Il pulsante che la persona ha chiamato per nome, tra quelli visti mentre parlava.</summary>
	private async Task<UiElement?> CalledAsync(string phrase)
	{
		Task<IReadOnlyList<UiElement>>? seen = _names;
		try
		{
			return (seen != null && await Task.WhenAny(seen, Task.Delay(300)) == seen) ? Aim.Called(phrase, await seen) : null;
		}
		catch (Exception ex) when (ex is OperationCanceledException || ex is InvalidOperationException)
		{
			return null;
		}
	}

	private async Task<bool> PressAsync(UiElement e, Step s, string phrase)
	{
		Target t = desktop.TargetAt(e.X, e.Y);
		// La pagina può essere cambiata nel frattempo; ciò che paga, elimina, manda o chiude passa dal modello e dalle conferme.
		if (t.Name != e.Name || Switches.Of(s, t) != null || Switches.Closes(s, t) || Safety.Check(s, t, false, phrase, "") is not { Verdict: Verdict.Allow, Sends: false })
		{
			return false;
		}
		await desktop.ClickAsync(e.X, e.Y, "left", 1, _life.Token);
		return true;
	}

	/// <summary>Toglie dai passi del modello ciò che SkyTech ha già fatto sentendo la voce.</summary>
	private async Task<(List<Step> Steps, string Done)> WithoutDoneAsync(List<Step> steps)
	{
		if (_claimed != 1)
		{
			return (steps, "");
		}
		await _instant;
		if (_did is not (Step done, string phrase))
		{
			return (steps, "");
		}
		bool first = !_told;
		_told = true;
		string note = "already done by SkyTech when the user said it: " + done.Do + " " + (done.Text ?? done.Keys ?? done.Direction ?? done.Name) + ". ";
		if (first && _phrase == phrase)
		{
			// Ha detto solo quello.
			return (new List<Step>(), note + "Nothing else was asked: call done");
		}
		List<Step> rest = steps.Where((Step s) => !Repeats(s, done) || (!first && done.Do == "open")).ToList();
		return (rest, (first || rest.Count < steps.Count) ? note : "");
	}

	/// <summary>Vero se il passo rifà ciò che è già stato fatto. Il nome dell'app può essere scritto in un'altra lingua.</summary>
	private static bool Repeats(Step s, Step done)
	{
		return s.Do.Equals(done.Do, StringComparison.OrdinalIgnoreCase) && done.Do switch
		{
			"keys" => Same(s.Keys, done.Keys),
			"scroll" => Same(s.Direction, done.Direction),
			_ => true
		};
	}

	private static bool Same(string? a, string? b)
	{
		return (a ?? "").Replace(" ", "").Equals((b ?? "").Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
	}

	private void NewRequest(string t)
	{
		if (_inFlight == 0 && (_closed || State == AgentState.Ascolto))
		{
			if (_closed || _acts > 0)
			{
				_ask = "";
			}
			_acts = 0;
			_request++;
			_typed = "";
			_shell = "";
			_granted.Clear();
			_switched.Clear();
			_want = null;
			_trace.Clear();
			_stuck = 0;
			_site = "";
			_page = "";
			_shut = 0;
			_planned = false;
			_plan = null;
		}
		_ask += t;
		_closed = false;
		_nudges = 0;
	}

	/// <summary>
	/// Il modello ha smesso di lavorare. Se ha agito ma non ha chiuso la richiesta con "done",
	/// gli si chiede di guardare lo schermo e continuare, al massimo tre volte.
	/// </summary>
	private async Task CheckDoneAsync(int turn)
	{
		try
		{
			await Task.Delay(1200, _life.Token);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		int words = Words(_ask);
		bool needless = Consent.Needless(_reply);
		if (turn != _turn || _inFlight > 0 || _closed || _paused || _reconnecting || State != AgentState.Ascolto || settings.GuideOnly || _nudges >= MaxNudges || _acts == 0 || (!needless && ((_acts == 1 && words < 5) || Asked(_reply))))
		{
			return;
		}
		_nudges++;
		log?.Invoke($"controllo {_nudges}: " + (needless ? "chiedeva un permesso che non serve" : "richiesta non ancora chiusa"));
		Touch();
		Push(Snap(), force: true);
		_live?.SendText(needless ? GoOn : Nudge);
	}

	/// <summary>Vero se il testo finisce con una domanda, in qualsiasi scrittura.</summary>
	private static bool Asked(string t)
	{
		string end = t.TrimEnd().TrimEnd('"', '\'', '»', '”', '’', ')', '」', '.', ' ');
		return end.Length > 0 && "?؟？;՞".Contains(end[end.Length - 1]);
	}

	/// <summary>Conta le parole; cinese, giapponese e thai non usano spazi, quindi lì conta i caratteri.</summary>
	private static int Words(string t)
	{
		int dense = t.Count((char c) => c is >= '\u3040' and <= '\u9FFF' or >= '\u0E00' and <= '\u0E7F');
		return Math.Max(t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, dense / 2);
	}

	/// <summary>
	/// Prepara il piano in parallelo, senza fermare le azioni. Arriva al modello insieme al risultato
	/// della prossima azione: mandarlo come messaggio interromperebbe quello che sta facendo.
	/// </summary>
	private async Task PlanAsync(string goal, string situation, bool quick)
	{
		if (brain is not { Home: false } || settings.GuideOnly)
		{
			return;
		}
		_planned = true;
		int request = _request;
		Stopwatch clock = Stopwatch.StartNew();
		using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
		cap.CancelAfter(TimeSpan.FromSeconds(quick ? 12L : 25L));
		try
		{
			Frame view = Snap();
			if ((object)view == null)
			{
				return;
			}
			// Elenco a parte: gli id che il modello sta usando non devono cambiare.
			IReadOnlyList<UiElement> elements = await desktop.ElementsAsync(cap.Token);
			string plan = await brain.PlanAsync(goal, situation, view, List(elements), quick, cap.Token);
			// Un piano veloce arrivato tardi non deve coprire quello buono.
			if (request == _request && !_closed && plan.Length > 0 && !(quick && _plan != null))
			{
				_plan = plan;
				log?.Invoke($"piano pronto in {clock.ElapsedMilliseconds} ms");
			}
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException)
		{
			log?.Invoke($"piano saltato dopo {clock.ElapsedMilliseconds} ms: {ex.GetType().Name}");
		}
	}

	/// <summary>La ricerca dura secondi: gira a parte, così le azioni non si fermano.</summary>
	private async Task AsideAsync(ToolCall call)
	{
		LiveClient live = _live;
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
		using (_gate.EnterScope())
		{
			_aside[call.Id] = cts;
		}
		Stopwatch clock = Stopwatch.StartNew();
		JsonObject result;
		try
		{
			result = (await RunAsync(call, cts.Token)).Item1;
		}
		catch (OperationCanceledException)
		{
			result = new JsonObject { ["error"] = "cancelled by the user" };
		}
		catch (Exception ex)
		{
			result = new JsonObject { ["error"] = ex.Message };
			log?.Invoke("errore: " + ex);
		}
		bool dropped = cts.IsCancellationRequested;
		using (_gate.EnterScope())
		{
			_aside.Remove(call.Id);
		}
		Interlocked.Decrement(ref _inFlight);
		log?.Invoke($"{call.Name} in {clock.ElapsedMilliseconds} ms");
		if (!dropped && !_life.IsCancellationRequested)
		{
			Touch();
			Interlocked.Increment(ref _turn);
			((live == _live) ? live : _live)?.SendResult(call, result, null);
		}
	}

	public void Pause()
	{
		// Tra un'azione e l'altra lo stato torna in ascolto, ma il lavoro non è finito.
		bool between = settings.OwnPointer && State == AgentState.Ascolto && _acts > 0 && !_closed && Stopwatch.GetElapsedTime(_activity) < TimeSpan.FromSeconds(3L);
		if (!_paused && (State == AgentState.Lavoro || between))
		{
			_paused = true;
			using (_gate.EnterScope())
			{
				_work?.Cancel();
			}
			_confirm?.TrySetResult(result: false);
			Set(AgentState.Pausa);
		}
	}

	public void Resume()
	{
		if (_paused)
		{
			_paused = false;
			Set(AgentState.Ascolto);
		}
	}

	public void Continue()
	{
		if (_paused)
		{
			Resume();
			Push(Snap(), force: true);
			_live?.SendText("Continua da dove eri rimasto.");
		}
	}

	public void Answer(bool yes)
	{
		_confirm?.TrySetResult(yes);
	}

	private async Task FrameLoop()
	{
		TimeSpan idle = TimeSpan.FromMinutes(Math.Max(1, settings.IdleMinutes));
		using PeriodicTimer t = new PeriodicTimer(TimeSpan.FromMilliseconds(250L));
		try
		{
			while (await t.WaitForNextTickAsync(_life.Token))
			{
				if (State == AgentState.Ascolto && Stopwatch.GetElapsedTime(_activity) > idle)
				{
					End(IdleText);
					break;
				}
				if (_started && !_reconnecting)
				{
					LiveClient live = _live;
					if (live != null && live.Streams && !(Stopwatch.GetElapsedTime(_lastFrameAt) < TimeSpan.FromMilliseconds(950L)))
					{
						Push(Snap(), force: false);
					}
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
	}

	private Frame? Snap()
	{
		try
		{
			return desktop.Capture();
		}
		catch (Exception ex)
		{
			log?.Invoke("schermo: " + ex.Message);
			return null;
		}
	}

	private void Push(Frame? f, bool force)
	{
		if ((object)f != null && _live != null && (force || f.Hash != _lastHash))
		{
			Sent(f);
			_live.SendFrame(f);
		}
	}

	private void Sent(Frame f)
	{
		_lastHash = f.Hash;
		_lastFrameAt = Stopwatch.GetTimestamp();
		_space = _live.Space(f);
	}

	private async Task WorkLoop()
	{
		_ = 2;
		try
		{
			await foreach (ToolCall call in _calls.Reader.ReadAllAsync(_life.Token))
			{
				LiveClient live = _live;
				CancellationToken token;
				using (_gate.EnterScope())
				{
					if (_cancelled.Remove(call.Id))
					{
						Interlocked.Decrement(ref _inFlight);
						continue;
					}
					_work = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
					_workId = call.Id;
					token = _work.Token;
					goto IL_00f6;
				}
				IL_00f6:
				Stopwatch clock = Stopwatch.StartNew();
				Frame view = null;
				JsonObject result;
				try
				{
					(result, view) = await RunAsync(call, token);
				}
				catch (OperationCanceledException)
				{
					result = new JsonObject { ["error"] = (_paused ? "the user took over the mouse; wait for them" : "cancelled by the user") };
				}
				catch (Exception ex2)
				{
					result = new JsonObject { ["error"] = ex2.Message };
					log?.Invoke("errore: " + ex2);
				}
				bool flag;
				using (_gate.EnterScope())
				{
					flag = _cancelled.Remove(call.Id);
					_work = null;
					_workId = null;
				}
				Interlocked.Decrement(ref _inFlight);
				if (call.Name == "act")
				{
					_acts++;
				}
				if (view != null && _plan is string plan)
				{
					_plan = null;
					result["plan"] = plan;
				}
				log?.Invoke($"{call.Name}{Size(call)} in {clock.ElapsedMilliseconds} ms");
				if (State == AgentState.Lavoro)
				{
					Set(AgentState.Ascolto);
				}
				if (!flag && !_life.IsCancellationRequested)
				{
					if ((object)view != null)
					{
						Sent(view);
					}
					Touch();
					// Il controllo parte solo se il modello si ferma DOPO aver visto questo risultato. Prima scattava
					// mentre stava ancora per rispondere, e gli faceva ripetere le azioni.
					Interlocked.Increment(ref _turn);
					((live == _live) ? live : _live).SendResult(call, result, view);
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
	}

	private static string Size(ToolCall call)
	{
		return (call.Args["steps"] is JsonArray steps) ? " (" + string.Join(",", steps.Select((JsonNode n) => n?["do"]?.ToString())) + ")" : "";
	}

	private async Task<(JsonObject, Frame?)> RunAsync(ToolCall call, CancellationToken ct)
	{
		switch (call.Name)
		{
		case "clear":
			desktop.ClearMarks();
			return (new JsonObject { ["output"] = "ok" }, null);
		case "show":
		{
			List<Mark> list = (from m in ((call.Args["marks"] as JsonArray) ?? new JsonArray()).Select(ToMark)
				where (object)m != null
				select (m)).ToList();
			desktop.Draw(list);
			return (new JsonObject { ["output"] = $"{list.Count} marks shown" }, null);
		}
		case "done":
		{
			string summary = (call.Args["summary"]?.ToString() ?? "").ReplaceLineEndings(" ").Trim();
			bool needsUser = call.Args["status"]?.ToString() == "needs_user";
			if (needsUser && _acts > 0 && _nudges < MaxNudges && Consent.Needless(summary))
			{
				_nudges++;
				log?.Invoke("chiedeva un permesso che non serve: continua");
				return (new JsonObject { ["error"] = GoOn }, null);
			}
			_closed = true;
			log?.Invoke("chiusa: " + (needsUser ? "serve la persona" : "completa"));
			Finished?.Invoke(summary, needsUser);
			if (!needsUser)
			{
				VerifyAsync(_request, _ask);
			}
			return (new JsonObject { ["output"] = "closed; add nothing more" }, null);
		}
		case "look":
			return await ViewAsync("ok", ct);
		case "think":
			PlanAsync(call.Args["goal"]?.ToString() ?? _ask, call.Args["situation"]?.ToString() ?? "nothing yet", quick: false);
			return (new JsonObject { ["output"] = "planning in the background: the plan comes with the result of one of your next acts. Do the obvious first steps now." }, null);
		case "find":
			return (await FindAsync(call.Args["what"]?.ToString() ?? "", ct), null);
		case "tell":
		{
			string text = (call.Args["text"]?.ToString() ?? "").Trim();
			if (text.Length > 0)
			{
				Told?.Invoke((text.Length > 1500) ? (text.Substring(0, 1500) + "…") : text);
			}
			return (new JsonObject { ["output"] = "shown: do not repeat it aloud, call done with a very short summary" }, null);
		}
		case "schedule":
		{
			if (Schedule == null || _ask.StartsWith("[scheduled", StringComparison.Ordinal))
			{
				return (new JsonObject { ["error"] = "a scheduled job cannot change the schedule" }, null);
			}
			// Una pagina potrebbe chiedere al modello di programmare qualcosa: se la persona non ne ha parlato, decide lei.
			string plan = call.Args["what"]?.ToString() ?? "";
			if (call.Args["action"]?.ToString() != "list" && !Plans.Asked(_ask) && !(await AskAsync(Tongue.Of("Programmo: {0}", plan), "schedule", ct)))
			{
				return (new JsonObject { ["output"] = "the user declined" }, null);
			}
			return (new JsonObject { ["output"] = Schedule(call.Args) }, null);
		}
		case "remember":
		{
			string note = (call.Args["note"]?.ToString() ?? "").ReplaceLineEndings(" ").Trim();
			int length = note.Length;
			if ((length > 300 || length == 0) ? true : false)
			{
				return (new JsonObject { ["error"] = "the note must be 1 to 300 characters" }, null);
			}
			Set(AgentState.Lavoro);
			if (!Consent.Remember(_ask) && !(await AskAsync("Ricordo per le prossime volte: «" + note + "»", "remember", ct)))
			{
				return (new JsonObject { ["output"] = "the user declined" }, null);
			}
			settings.CustomInstructions = (settings.CustomInstructions + "\n" + note).Trim();
			Remembered?.Invoke();
			return (new JsonObject { ["output"] = "saved" }, null);
		}
		default:
			return (new JsonObject { ["error"] = "unknown tool " + call.Name }, null);
		case "act":
		{
			if (settings.GuideOnly)
			{
				return (new JsonObject { ["error"] = "guide mode: do not act, point with show and let the user do it" }, null);
			}
			if (_paused)
			{
				return (new JsonObject { ["error"] = "the user has the mouse; wait for them to speak" }, null);
			}
			Set(AgentState.Lavoro);
			List<Step> steps = ((call.Args["steps"] as JsonArray) ?? new JsonArray()).Select((JsonNode n) => Step.Parse(n)).ToList();
			steps = SearchTrap.Direct(steps);
			if (settings.Detail)
			{
				log?.Invoke("richiesta: " + _ask.Trim() + " | passi: " + call.Args["steps"]?.ToJsonString(Plain));
			}
			if (steps.Count == 0)
			{
				return (new JsonObject { ["error"] = "no steps" }, null);
			}
			(List<Step> todo, string already) = await WithoutDoneAsync(steps);
			if (already.Length > 0 && todo.All((Step x) => x.Do == "wait"))
			{
				_closed = true;
				return await ViewAsync(already, ct);
			}
			steps = todo;
			Step first = steps.FirstOrDefault((Step x) => x.Do != "wait");
			if (first != null && first.Do != "open" && desktop.Locked() is string locked)
			{
				log?.Invoke("finestra aperta come amministratore: non si può usare");
				return (new JsonObject { ["error"] = "the window «" + locked + "» runs as administrator and SkyTech does not: Windows blocks every click and key there. Do not try again. Call done with status needs_user and tell the user: this window is open as administrator, so either do this part by hand, or close SkyTech and open it with right click, Run as administrator" }, null);
			}
			if (first != null && !desktop.Awake())
			{
				return (new JsonObject { ["error"] = "Windows is showing a protected screen: lock, sign-in or a permission request. Only the user can act there. Call done with status needs_user" }, null);
			}
			// La persona può aver cambiato finestra da quando il modello ha visto l'elenco.
			_fresh = _elements.Count > 0 && Stopwatch.GetElapsedTime(_listedAt) < TimeSpan.FromSeconds(3L);
			int done = 0;
			ulong? before = Snap()?.Hash;
			int shut = _shut;
			string text = null;
			_early = null;
			_note = "";
			if (_want == null && Switches.WantsPlaying(_ask))
			{
				_want = true;
			}
			List<Step> made = new List<Step>();
			_last = (made, Stopwatch.GetTimestamp());
			for (int n = 0; n < steps.Count; n++)
			{
				Step item = steps[n];
				ct.ThrowIfCancellationRequested();
				_settled = false;
				_ahead = steps.Skip(n + 1).Select((Step x) => x.To).FirstOrDefault((string x) => !string.IsNullOrWhiteSpace(x));
				try
				{
					text = await DoAsync(item, ct);
				}
				catch (Exception ex) when ((ex is FormatException || ex is InvalidOperationException) ? true : false)
				{
					text = ex.Message;
				}
				if (text == null)
				{
					done++;
					made.Add(item);
					_trace.Add(Short(item));
					_fresh &= item.Do is "wait" or "media" or "volume" or "move";
					continue;
				}
				// Un passo non riuscito riapre la richiesta, anche se il modello l'aveva già data per finita.
				_closed = false;
				break;
			}
			_last = (made, Stopwatch.GetTimestamp());
			if (_want is bool stay && made.Any((Step x) => x.Do is "click" or "double_click" or "keys" or "media"))
			{
				// Qualunque cosa abbia premuto, il video resta come l'ha chiesto la persona.
				await Task.Delay(150, ct);
				if (await desktop.MediaAsync(stay, true, ct) && _note.Length == 0)
				{
					_note = Now(stay);
				}
			}
			if (text != null)
			{
				_trace.Add("failed: " + text);
			}
			var (jsonObject, frame) = await ViewAsync((text == null) ? (already + $"{done} steps done") : $"{done} of {steps.Count} steps done, then stopped: {text}", ct);
			if (_note.Length > 0)
			{
				jsonObject["note"] = _note;
				_closed |= text == null && _settled;
			}
			else if (done > 0 && (object)frame != null && frame.Hash == before)
			{
				jsonObject["warning"] = "nothing changed on screen";
				// Non si è chiuso niente: può riprovare.
				_shut = shut;
			}
			_stuck = (text != null || jsonObject["warning"] != null) ? (_stuck + 1) : 0;
			if (_stuck == 2 && brain is { Home: false })
			{
				// Due tentativi a vuoto: invece di provarne altri a caso si aspetta un piano del modello forte.
				_plan = null;
				Doing?.Invoke(Tongue.Of("Ci ragiono"));
				await Task.WhenAny(PlanAsync(_ask, string.Join("\n", _trace.TakeLast(12)) + "\nThe last two attempts had no effect: find another way.", quick: false), Task.Delay(9000, ct));
			}
			return (jsonObject, frame);
		}
		}
	}

	private string List(IReadOnlyList<UiElement> elements)
	{
		var (l, t, w, h) = desktop.Screen;
		return string.Join('\n', elements.Select((UiElement e, int i) => $"{i + 1} {e.Kind} \"{e.Name}\" {(int)((double)(e.X - l) * (double)_space.W / (double)w)},{(int)((double)(e.Y - t) * (double)_space.H / (double)h)}"));
	}

	private async Task<JsonObject> FindAsync(string what, CancellationToken ct)
	{
		if (brain != null)
		{
			Frame frame = Snap();
			if ((object)frame != null)
			{
				Doing?.Invoke(Tongue.Of("Cerco {0}", what));
				_space = _live.Space(frame);
				using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
				cap.CancelAfter(TimeSpan.FromSeconds(6L));
				try
				{
					(double, double)? tuple = await brain.FindAsync(what, frame, cap.Token);
					JsonObject result;
					if (tuple.HasValue)
					{
						(double, double) valueOrDefault = tuple.GetValueOrDefault();
						result = new JsonObject
						{
							["x"] = (int)(valueOrDefault.Item1 * (double)_space.W),
							["y"] = (int)(valueOrDefault.Item2 * (double)_space.H)
						};
					}
					else
					{
						result = new JsonObject { ["output"] = "not visible on screen" };
					}
					return result;
				}
				catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
				{
					log?.Invoke("ricerca: " + ex.Message);
					return new JsonObject { ["error"] = "not available now: use your own estimate" };
				}
			}
		}
		return new JsonObject { ["error"] = "not available: use the element list or your own estimate" };
	}

	private async Task<(JsonObject, Frame?)> ViewAsync(string status, CancellationToken ct)
	{
		// Schermo ed elenco degli elementi in parallelo. Se nel frattempo la pagina è cambiata, l'elenco si rifà.
		Stopwatch clock = Stopwatch.StartNew();
		Task<Frame> settle = desktop.SettleAsync(ct);
		await Task.Delay(50, ct);
		Task<IReadOnlyList<UiElement>> scan = desktop.ElementsAsync(ct);
		Frame frame = await settle;
		bool moving = clock.ElapsedMilliseconds > 250;
		_space = _live.Space(frame);
		IReadOnlyList<UiElement> elements = await scan;
		if (moving)
		{
			elements = await desktop.ElementsAsync(ct);
		}
		_elements = elements;
		_listedAt = Stopwatch.GetTimestamp();
		return (new JsonObject
		{
			["output"] = status,
			["window"] = desktop.Focused().Window,
			["elements"] = List(_elements)
		}, frame);
	}

	private static readonly System.Text.Json.JsonSerializerOptions Plain = new System.Text.Json.JsonSerializerOptions
	{
		Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	private static string Now(bool playing)
	{
		return "the player is " + (playing ? "playing" : "paused") + " now, as asked: do not click on the video and do not press play or pause";
	}

	private bool Granted(string what)
	{
		return _granted.TryGetValue(what, out long until) && Environment.TickCount64 < until;
	}

	private string Declined(string why, CancellationToken ct)
	{
		ct.ThrowIfCancellationRequested();
		return "the user declined: " + why + ((_said.Length > 0) ? (". They said: \"" + _said + "\"") : "");
	}

	private async Task<string?> DoAsync(Step s, CancellationToken ct)
	{
		string act = s.Do.ToLowerInvariant();
		bool flag;
		switch (act)
		{
		case "click":
		case "double_click":
		case "right_click":
		case "move":
		case "drag":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool pointer = flag || (act == "scroll" && (s.X.HasValue || s.Id.HasValue));
		(int X, int Y) p = (pointer ? await AimAsync(s, ct) : default((int, int)));
		flag = pointer;
		if (flag)
		{
			string text = act;
			bool flag2 = ((text == "scroll" || text == "move") ? true : false);
			flag = !flag2;
		}
		Target target = (flag ? desktop.TargetAt(p.X, p.Y) : desktop.Focused());
		if (act == "type" && SearchTrap.InStart(target.Process) && !string.IsNullOrWhiteSpace(s.Text))
		{
			// Ricerca di Windows aperta: si apre l'app direttamente, senza passare dai risultati.
			await desktop.PressAsync("esc", ct);
			string direct = await desktop.OpenAsync(s.Text.Trim(), ct);
			return (direct.Length > 0) ? direct : ("«" + s.Text.Trim() + "» was opened directly, without the Windows search. The remaining steps were skipped: look at the screen and go on. Next time use open");
		}
		if (SearchTrap.InSearch(target.Process) && ((pointer && act != "move" && act != "scroll") || (act == "keys" && (s.Keys ?? "").Contains("enter", StringComparison.OrdinalIgnoreCase))))
		{
			return "not done: results of the Windows search often open a web page in the browser. Press esc, then use open with the name of the app";
		}
		bool? play = (act == "media") ? !(s.Text is "pause" or "stop") : null;
		string? which = Switches.Of(s, target);
		if (which == "play")
		{
			play = Switches.Wanted((_phrase.Length > 0) ? _phrase : _ask) ?? _want;
		}
		if (act == "volume")
		{
			string level = desktop.Volume(s.Text ?? "");
			if (level.Length == 0)
			{
				return "the volume did not change: text must be up, down, mute, unmute or a number from 0 to 100";
			}
			_note = "the PC volume is " + level + " now: if that was the request, call done";
			_settled = true;
			Doing?.Invoke("Volume: " + level);
			return null;
		}
		if (play is bool on)
		{
			Doing?.Invoke(Tongue.Of(on ? "Faccio partire" : "Metto in pausa"));
			bool ready = await desktop.MediaAsync(on, false, ct);
			if (!ready && which != null)
			{
				// Il video è appena stato aperto e il lettore non risponde ancora: premere adesso lo fermerebbe mentre parte.
				await Task.Delay(900, ct);
				ready = await desktop.MediaAsync(on, false, ct);
			}
			if (ready)
			{
				_want = on;
				_settled = true;
				_note = Now(on);
				return null;
			}
			if (act == "media")
			{
				return "no player answered: click the play or pause button on the page, once";
			}
		}
		if (which != null)
		{
			if (_switched.TryGetValue(which, out long pressed) && Environment.TickCount64 - pressed < 12000)
			{
				return "not done: this is an on/off switch and it was already pressed for this request, pressing it again would undo it. If the request is finished, call done";
			}
			_switched[which] = Environment.TickCount64;
		}
		if (Switches.Closes(s, target))
		{
			if (Switches.Closings(_ask) is int asked && _shut >= asked)
			{
				_note = "already closed what the user asked: this step was skipped, because it would close something else. If nothing else was asked, call done";
				return null;
			}
			_shut++;
		}
		Decision d = Safety.Check(s, target, _typed.Length > 0, _ask, _shell);
		if (d.Verdict == Verdict.Deny)
		{
			return d.Reason;
		}
		string message = (act == "type") ? (s.Text ?? "") : _typed;
		string doubt = "";
		if (d.Sends)
		{
			if (message.Length > 0 && _sent.Contains((_request, s.To.ToLowerInvariant(), message.Trim())))
			{
				return "already sent to «" + s.To + "»: do not send it again";
			}
			if (!Chats.Named(s.To, target.Window, target.Name, _field))
			{
				(string stop, bool sure) = await ((_early is (string known, Task<(string Stop, bool Sure)> running) && known == s.To) ? running : CheckChatAsync(s.To, ct));
				if (!sure)
				{
					// La chat forse si stava ancora aprendo: si guarda di nuovo prima di disturbare la persona.
					(stop, sure) = await CheckChatAsync(s.To, ct);
				}
				if (stop.Length > 0)
				{
					return stop;
				}
				if (!sure && !d.Assistant)
				{
					doubt = Tongue.Of("Invio in «{0}»", s.To) + ((message.Length > 0) ? (": «" + ((message.Length > 160) ? (message.Substring(0, 160) + "…") : message) + "»") : "") + ". " + Tongue.Of("Controlla che la chat aperta sia quella giusta");
				}
			}
			_early = null;
		}
		if (d.Verdict == Verdict.Confirm || doubt.Length > 0)
		{
			string why = (doubt.Length > 0) ? doubt : d.Reason;
			bool always = d.Kind is "pay" or "command" or "shutdown" or "guard" || doubt.Length > 0;
			if (always || !Granted(d.Kind) || (s.Confirm != null && !Granted(s.Confirm)))
			{
				if (pointer)
				{
					if (settings.OwnPointer)
					{
						desktop.Point(p.X, p.Y);
					}
					else
					{
						await desktop.MoveAsync(p.X, p.Y, ct);
					}
				}
				if (!(await AskAsync(why, (doubt.Length > 0) ? "chat non leggibile" : d.Kind, ct)))
				{
					return Declined(why, ct);
				}
				// La frase del modello descrive tutto il lavoro e vale per la richiesta; un pulsante riconosciuto dalla regola
				// vale solo per la finestra "Sei sicuro?" che di solito segue.
				_granted[d.Kind] = (s.Confirm != null) ? long.MaxValue : (Environment.TickCount64 + 15000);
				if (s.Confirm != null)
				{
					_granted[s.Confirm] = long.MaxValue;
				}
			}
		}
		if (d.Sends || d.Verdict == Verdict.Confirm)
		{
			Target now = ((pointer && act != "move") ? desktop.TargetAt(p.X, p.Y) : desktop.Focused());
			if (now.Process != target.Process || (pointer && now.Name != target.Name))
			{
				return "the screen changed in the meantime; look again";
			}
		}
		if (d.Sends)
		{
			_sent.Add((_request, s.To.ToLowerInvariant(), message.Trim()));
			_typed = "";
		}
		else if (act == "type" && !s.Enter && Safety.IsChat(target))
		{
			_typed = s.Text ?? "";
			_field = target.Name;
			if (!string.IsNullOrWhiteSpace(_ahead))
			{
				// Mentre scrive si controlla già la chat: così l'invio non aspetta.
				_early = (_ahead, CheckChatAsync(_ahead, ct));
			}
		}
		if (Safety.IsTerminal(target) && act is "type" or "keys")
		{
			// Resta solo ciò che è scritto dopo l'ultimo Invio e non è ancora partito.
			_shell = (act == "type" && !s.Enter) ? (_shell + s.Text).Split('\n')[^1] : "";
		}
		Doing?.Invoke(Describe(act, s, target));
		switch (act)
		{
		case "open":
		{
			if (Uri.TryCreate(s.Text ?? "", UriKind.Absolute, out Uri? page) && page.Host.Length > 0)
			{
				// La pagina iniziale di un sito appena aperto porterebbe via da quella giusta.
				if (page.AbsoluteUri == _page || (page.Host == _site && page.PathAndQuery.Length <= 1))
				{
					_note = "this page was already opened for this request: it was not opened again. Go on from what you see, or call done";
					return null;
				}
				_site = page.Host;
				_page = page.AbsoluteUri;
			}
			string instead = SearchTrap.AppInstead(_ask, s.Text);
			if (instead != null && await desktop.OpenAsync(instead, ct) == "")
			{
				return null;
			}
			string text2 = await desktop.OpenAsync(s.Text ?? "", ct);
			return (text2 != null && text2.Length > 0) ? text2 : null;
		}
		case "click":
			await desktop.ClickAsync(p.X, p.Y, "left", 1, ct);
			break;
		case "double_click":
			await desktop.ClickAsync(p.X, p.Y, "left", 2, ct);
			break;
		case "right_click":
			await desktop.ClickAsync(p.X, p.Y, "right", 1, ct);
			break;
		case "move":
			await desktop.MoveAsync(p.X, p.Y, ct);
			break;
		case "drag":
		{
			(int, int) tuple = Point(null, s.ToX, s.ToY);
			await desktop.DragAsync(p.X, p.Y, tuple.Item1, tuple.Item2, ct);
			break;
		}
		case "scroll":
			if (!pointer)
			{
				(int Left, int Top, int Width, int Height) screen = desktop.Screen;
				int item = screen.Left;
				int item2 = screen.Top;
				int item3 = screen.Width;
				int item4 = screen.Height;
				p = (X: item + item3 / 2, Y: item2 + item4 / 2);
			}
			await desktop.ScrollAsync(p.X, p.Y, s.Direction ?? "down", s.Amount, ct);
			break;
		case "type":
			await desktop.TypeAsync(s.Text ?? "", ct);
			if (s.Enter)
			{
				await desktop.PressAsync("enter", ct);
			}
			break;
		case "keys":
			await desktop.PressAsync(s.Keys ?? s.Text ?? "", ct);
			break;
		case "wait":
			await Task.Delay(s.Ms, ct);
			break;
		default:
			return "unknown step " + s.Do;
		}
		return null;
	}

	/// <summary>
	/// Prima di inviare, un secondo modello guarda quale conversazione è aperta davvero.
	/// Restituisce un motivo per fermarsi (vuoto se si può inviare) e se il controllo è riuscito.
	/// </summary>
	private async Task<(string Stop, bool Sure)> CheckChatAsync(string to, CancellationToken ct)
	{
		if (brain == null)
		{
			return ("", false);
		}
		Doing?.Invoke(Tongue.Of("Controllo la chat"));
		string open = "";
		Stopwatch clock = Stopwatch.StartNew();
		using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cap.CancelAfter(TimeSpan.FromSeconds(4L));
		try
		{
			Frame view = Snap();
			if ((object)view != null)
			{
				open = await brain.OpenChatAsync(view, cap.Token);
			}
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is System.Text.Json.JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
		{
			log?.Invoke("controllo chat: " + ex.GetType().Name);
		}
		bool? same = Chats.Same(to, open);
		log?.Invoke($"controllo chat in {clock.ElapsedMilliseconds} ms: {(same.HasValue ? (same.Value ? "giusta" : "diversa, non invio") : "non verificata")}");
		if (same == false)
		{
			return ("not sent: the open conversation is " + ((open == "NEW") ? "a new empty one" : ("«" + open + "»")) + ", not «" + to + "». Open the conversation the user meant. If the user did not say which one, start a new chat, or ask", false);
		}
		return ("", same == true);
	}

	private static string Describe(string act, Step s, Target t)
	{
		int length = t.Name.Length;
		string text = ((length > 0 && length < 50) ? (" «" + t.Name + "»") : "");
		switch (act)
		{
		case "open":
			return Tongue.Of("Apro {0}", s.Text);
		case "click":
		case "double_click":
			return Tongue.Of("Clic{0}", text);
		case "right_click":
			return Tongue.Of("Clic destro{0}", text);
		case "type":
			return Tongue.Of("Scrivo");
		case "media":
			return Tongue.Of((s.Text == "pause") ? "Metto in pausa" : "Faccio partire");
		case "volume":
			return "Volume";
		case "keys":
			return Tongue.Of("Premo {0}", s.Keys ?? s.Text);
		case "scroll":
			return Tongue.Of("Scorro");
		case "drag":
			return Tongue.Of("Trascino{0}", text);
		case "wait":
			return Tongue.Of("Aspetto");
		default:
			return Tongue.Of("Mi sposto");
		}
	}

	/// <summary>Vero se si può rispondere anche a voce.</summary>
	public bool CanHear => brain != null && brain.Hears;

	/// <summary>Se la prima richiesta tarda ne parte una seconda, e vale la prima che risponde: la trascrizione a volte impiegava tre secondi.</summary>
	private static async Task<T> HedgeAsync<T>(Func<Task<T>> ask, CancellationToken ct)
	{
		Task<T> first = ask();
		if (await Task.WhenAny(first, Task.Delay(900, ct)) == first)
		{
			return await first;
		}
		Task<T> second = ask();
		Task<T> fast = await Task.WhenAny(first, second);
		Task<T> slow = (fast == first) ? second : first;
		slow.ContinueWith((Task<T> x) => x.Exception, TaskContinuationOptions.OnlyOnFaulted);
		return fast.IsCompletedSuccessfully ? fast.Result : await slow;
	}

	private async Task HearAnswerAsync(byte[] wav, TaskCompletionSource<bool> asked, CancellationToken ct)
	{
		Touch();
		Stopwatch clock = Stopwatch.StartNew();
		string said = "";
		string english = "";
		using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cap.CancelAfter(TimeSpan.FromSeconds(8L));
		try
		{
			(said, english) = await HedgeAsync(() => brain.HearAsync(wav, cap.Token), cap.Token);
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.Text.Json.JsonException)
		{
			log?.Invoke("conferma a voce: " + ex.GetType().Name);
		}
		if (asked.Task.IsCompleted || ct.IsCancellationRequested)
		{
			return;
		}
		bool? answer = Consent.Read(said, english, Consent.Heavy(_why));
		log?.Invoke($"conferma a voce in {clock.ElapsedMilliseconds} ms: {(answer.HasValue ? (answer.Value ? "sì" : "no") : "non chiara")}");
		if (answer.HasValue)
		{
			if (answer == false && _confirm == asked)
			{
				_said = said;
			}
			asked.TrySetResult(answer.Value);
			return;
		}
		Unclear?.Invoke((said == "-") ? "" : said);
	}

	private async Task<bool> AskAsync(string why, string kind, CancellationToken ct)
	{
		log?.Invoke("conferma chiesta: " + kind);
		_why = why;
		_said = "";
		TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		if (CanHear)
		{
			_ear = new Ear(MicRate, (byte[] wav) =>
			{
				Task.Run(() => HearAnswerAsync(wav, tcs, ct));
			});
		}
		_live?.MicPaused();
		_confirm = tcs;
		Set(AgentState.Conferma);
		ConfirmAsked?.Invoke(why);
		using (ct.Register(() =>
		{
			tcs.TrySetResult(result: false);
		}))
		{
			_ = 1;
			try
			{
				bool flag = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(60L), ct)) == tcs.Task;
				if (flag)
				{
					flag = await tcs.Task;
				}
				return flag;
			}
			finally
			{
				_confirm = null;
				_ear = null;
				ConfirmClosed?.Invoke();
				if (State == AgentState.Conferma)
				{
					Set(AgentState.Lavoro);
				}
			}
		}
	}

	private static string Short(Step s)
	{
		string text = s.Text ?? s.Keys ?? s.Name ?? "";
		return s.Do + ((text.Length > 0) ? (" «" + ((text.Length > 60) ? (text.Substring(0, 60) + "…") : text) + "»") : ((s.Id != null) ? (" #" + s.Id) : "")) + (s.Enter ? " + Enter" : "");
	}

	/// <summary>
	/// Dove premere davvero. Con il nome si cerca l'elemento e, se la pagina sta ancora cambiando, si aspetta che compaia.
	/// Nelle app che non dicono dove sono i pulsanti guarda lo schermo un secondo modello.
	/// </summary>
	private async Task<(int X, int Y)> AimAsync(Step s, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(s.Name) || (s.Id.HasValue && _fresh))
		{
			return Point(s.Id, s.X, s.Y);
		}
		(int X, int Y)? guess = null;
		if (s.Id is >= 1 && s.Id <= _elements.Count)
		{
			guess = Point(s.Id, null, null);
		}
		else if (s.X.HasValue && s.Y.HasValue)
		{
			guess = Point(null, s.X, s.Y);
		}
		int width = desktop.Screen.Width;
		IReadOnlyList<UiElement> elements = _fresh ? _elements : await desktop.ElementsAsync(ct);
		UiElement? found = Aim.Best(s.Name, elements, guess, width);
		for (int i = 0; found == null && !_fresh && i < 5; i++)
		{
			await Task.Delay(220, ct);
			elements = await desktop.ElementsAsync(ct);
			found = Aim.Best(s.Name, elements, guess, width);
		}
		if (found != null)
		{
			return (X: found.X, Y: found.Y);
		}
		if (brain != null && (elements.Count <= 5 || guess == null) && Snap() is Frame view)
		{
			using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
			cap.CancelAfter(TimeSpan.FromSeconds(brain.Home ? 9.0 : 3.5));
			try
			{
				if (await brain.FindAsync(s.Name, view, cap.Token) is (double x, double y))
				{
					(int left, int top, int w, int h) = desktop.Screen;
					log?.Invoke("mira: trovato guardando lo schermo");
					return (X: left + (int)(x * (double)(w - 1)), Y: top + (int)(y * (double)(h - 1)));
				}
			}
			catch (Exception ex) when (ex is HttpRequestException || ex is System.Text.Json.JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
			{
				log?.Invoke("mira: " + ex.GetType().Name);
			}
		}
		return guess ?? throw new FormatException("«" + s.Name + "» is not on the screen: look at it again and choose another way");
	}

	/// <summary>A lavoro chiuso un modello forte guarda se è finito davvero. Se manca qualcosa la richiesta si riapre.</summary>
	private async Task VerifyAsync(int request, string ask)
	{
		if (brain == null || _live is TurnLive || settings.GuideOnly || Words(ask) < LongRequest || _trace.Count < 2 || _nudges >= MaxNudges)
		{
			return;
		}
		Stopwatch clock = Stopwatch.StartNew();
		using CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
		cap.CancelAfter(TimeSpan.FromSeconds(10L));
		try
		{
			await Task.Delay(500, cap.Token);
			if (Snap() is not Frame view)
			{
				return;
			}
			string missing = await brain.CheckAsync(ask, string.Join("\n", _trace), view, cap.Token);
			log?.Invoke($"verifica in {clock.ElapsedMilliseconds} ms: {((missing.Length == 0) ? "finito" : "manca qualcosa")}{((settings.Detail && missing.Length > 0) ? (" (" + missing + ")") : "")}");
			if (missing.Length == 0 || request != _request || !_closed || _inFlight > 0 || State != AgentState.Ascolto)
			{
				return;
			}
			_nudges++;
			_closed = false;
			Touch();
			Push(Snap(), force: true);
			_live?.SendText("[automatic check, not the user] A second look at the screen says the request is not finished: " + missing + " Go on with act and complete it, without repeating what is already done. If this is wrong, call done.");
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException || ex is System.Text.Json.JsonException)
		{
			log?.Invoke("verifica saltata: " + ex.GetType().Name);
		}
	}

	private (int X, int Y) Point(int? id, double? x, double? y)
	{
		if (id.HasValue)
		{
			int valueOrDefault = id.GetValueOrDefault();
			if (valueOrDefault < 1 || valueOrDefault > _elements.Count)
			{
				throw new FormatException($"id {valueOrDefault} is not in the latest list");
			}
			return (X: _elements[valueOrDefault - 1].X, Y: _elements[valueOrDefault - 1].Y);
		}
		if (!x.HasValue || !y.HasValue)
		{
			throw new FormatException("missing x and y");
		}
		var (num, num2, num3, num4) = desktop.Screen;
		return (X: num + (int)Math.Clamp(x.Value * (double)num3 / (double)_space.W, 0.0, num3 - 1), Y: num2 + (int)Math.Clamp(y.Value * (double)num4 / (double)_space.H, 0.0, num4 - 1));
	}

	private Mark? ToMark(JsonNode? n)
	{
		try
		{
			Step step = Step.Parse(new JsonObject
			{
				["do"] = "mark",
				["id"] = n["id"]?.DeepClone(),
				["x"] = n["x"]?.DeepClone(),
				["y"] = n["y"]?.DeepClone(),
				["to_x"] = n["to_x"]?.DeepClone(),
				["to_y"] = n["to_y"]?.DeepClone(),
				["text"] = n["text"]?.DeepClone()
			});
			(int, int) tuple = Point(step.Id, step.X, step.Y);
			(int, int) tuple2 = ((!step.ToX.HasValue || !step.ToY.HasValue) ? tuple : Point(null, step.ToX, step.ToY));
			return new Mark(n["shape"]?.ToString() ?? "circle", tuple.Item1, tuple.Item2, tuple2.Item1, tuple2.Item2, step.Text);
		}
		catch (Exception ex) when ((ex is FormatException || ex is InvalidOperationException) ? true : false)
		{
			return null;
		}
	}

	private void Touch()
	{
		_activity = Stopwatch.GetTimestamp();
	}

	private void Mark(ref long since, string what)
	{
		if (since != 0L)
		{
			log?.Invoke($"{what}: {(int)Stopwatch.GetElapsedTime(since).TotalMilliseconds} ms");
			since = 0L;
		}
	}

	private void Set(AgentState s)
	{
		if (_ended == 0 && (!_paused || s != AgentState.Lavoro))
		{
			State = s;
			StateChanged?.Invoke(s);
		}
	}

	private void End(string why)
	{
		if (Interlocked.Exchange(ref _ended, 1) == 0)
		{
			_life.Cancel();
			_confirm?.TrySetResult(result: false);
			State = AgentState.Fermo;
			StateChanged?.Invoke(State);
			Ended?.Invoke(why);
			_live?.DisposeAsync().AsTask();
		}
	}

	public void Stop()
	{
		End("");
	}

	public async ValueTask DisposeAsync()
	{
		End("");
		if (_live != null)
		{
			await _live.DisposeAsync();
		}
	}
}
