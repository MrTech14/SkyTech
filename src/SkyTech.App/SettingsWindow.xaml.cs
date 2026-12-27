using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using SkyTech.Core;

namespace SkyTech.App;

public partial class SettingsWindow : Window
{
	private readonly Settings _s;

	/// <summary>Chiavi e modelli scritti nella finestra, uno per intelligenza artificiale: si salvano tutti insieme.</summary>
	private readonly Dictionary<Provider, string> _keys;

	private readonly Dictionary<Provider, string> _models;

	private string _address;

	/// <summary>Indirizzo messo riconoscendo la chiave: se la chiave cambia va tolto, o la nuova finirebbe all'azienda di prima.</summary>
	private string _guessed = "";

	private bool _ready;

	/// <summary>Modelli già preparati su questo PC: quello che vede e quello che ascolta.</summary>
	private (string Model, string Ear) _here;

	private readonly CancellationTokenSource _open = new CancellationTokenSource();

	private Provider Now => (UseOpenAI.IsChecked == true) ? Provider.OpenAI : ((UseClaude.IsChecked == true) ? Provider.Claude : ((UseOther.IsChecked == true) ? Provider.Other : ((UseLocal.IsChecked == true) ? Provider.Local : Provider.Gemini)));

	public SettingsWindow(Settings s, Provider? start = null)
	{
		InitializeComponent();
		MaxHeight = Math.Min(860.0, SystemParameters.WorkArea.Height - 8.0);
		_s = s;
		_keys = new Dictionary<Provider, string>
		{
			[Provider.Gemini] = Store.Reveal(s.GeminiKeyProtected),
			[Provider.OpenAI] = Store.Reveal(s.OpenAIKeyProtected),
			[Provider.Claude] = Store.Reveal(s.ClaudeKeyProtected),
			[Provider.Other] = Store.Reveal(s.OtherKeyProtected),
			[Provider.Local] = ""
		};
		_models = new Dictionary<Provider, string>
		{
			[Provider.Gemini] = s.GeminiModel,
			[Provider.OpenAI] = s.OpenAIModel,
			[Provider.Claude] = s.ClaudeModel,
			[Provider.Other] = s.OtherModel,
			[Provider.Local] = s.LocalModel
		};
		_here = (s.LocalModel, s.LocalEar);
		Closed += (object? _, EventArgs _) => _open.Cancel();
		_address = s.OtherAddress;
		_guessed = Services.Find(_keys[Provider.Other])?.Service?.Address ?? "";
		foreach (Service known in Services.Unmarked)
		{
			RadioButton choice = new RadioButton
			{
				Content = known.Name,
				GroupName = "w",
				Tag = known.Address,
				IsChecked = known.Address == _address
			};
			choice.Checked += (object _, RoutedEventArgs _) => Address.Text = known.Address;
			Known.Children.Add(choice);
		}
		((start ?? s.Provider) switch
		{
			Provider.OpenAI => UseOpenAI,
			Provider.Claude => UseClaude,
			Provider.Other => UseOther,
			Provider.Local => UseLocal,
			_ => UseGemini
		}).IsChecked = true;
		(s.Speed switch
		{
			Speed.Calma => (ToggleButton)Slow, 
			Speed.Equilibrata => Mid, 
			_ => Fast, 
		}).IsChecked = true;
		((s.Thinking == Thinking.Ragionato) ? ThinkDeep : ThinkFast).IsChecked = true;
		(s.GuideOnly ? Guides : Does).IsChecked = true;
		Spoken.Text = s.Languages;
		OwnPointer.IsChecked = s.OwnPointer;
		MicOn.IsChecked = s.StartWithMic;
		Speak.IsChecked = s.SpeakReplies;
		Detail.IsChecked = s.Detail;
		AppName.Text = s.Name;
		Hot.Text = s.Hotkey;
		Custom.Text = s.CustomInstructions;
		foreach (TextBox box in new[] { AppName, Spoken, Custom })
		{
			box.TextChanged += (object _, TextChangedEventArgs _) => Lean(box);
		}
		(Tongue.Now switch
		{
			"ar" => (ToggleButton)UiAr,
			"en" => UiEn,
			_ => UiIt,
		}).IsChecked = true;
		_ready = true;
		Words();
		ApiKey.PasswordChanged += (object _, RoutedEventArgs _) =>
		{
			_keys[Now] = ApiKey.Password.Trim();
			Recognise();
		};
		Model.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			_models[Now] = Model.Text.Trim();
		};
		Address.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (_address != Address.Text.Trim().TrimEnd('/'))
			{
				_address = Address.Text.Trim().TrimEnd('/');
				// Il modello scelto era di un altro servizio.
				_models[Provider.Other] = "";
				Model.Text = (Now == Provider.Other) ? "" : Model.Text;
			}
		};
	}

	/// <summary>Cambia subito tutta la finestra; resta così solo se si salva.</summary>
	private void TongueSwap(object o, RoutedEventArgs e)
	{
		if (_ready)
		{
			Tongue.Now = ((o == UiAr) ? "ar" : ((o == UiEn) ? "en" : "it"));
			Words();
		}
	}

	private void Words()
	{
		Translate.Apply(this);
		// Solo il contenuto: girare la finestra di Windows sposterebbe anche le coordinate del mouse.
		Root.FlowDirection = (Tongue.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
		Problem.Text = "";
		ModeSwap(this, new RoutedEventArgs());
		ThinkSwap(this, new RoutedEventArgs());
		Fill();
		Lean(AppName);
		Lean(Spoken);
		Lean(Custom);
	}

	/// <summary>Ogni casella segue la scrittura del suo testo.</summary>
	private void Lean(TextBox box)
	{
		box.FlowDirection = ((box.Text.Trim().Length == 0) ? Root.FlowDirection : Translate.Way(box.Text));
	}

	private void Swap(object o, RoutedEventArgs e)
	{
		if (_ready)
		{
			Fill();
		}
	}

	private void ModeSwap(object o, RoutedEventArgs e)
	{
		if (ModeNote != null)
		{
			ModeNote.Text = ((Guides.IsChecked == true) ? Tongue.Of("Ti indica dove cliccare, ma non usa mouse e tastiera.") : Tongue.Of("Usa mouse e tastiera al posto tuo. Chiede solo prima di pagare, eliminare o spegnere il PC."));
		}
	}

	private void ThinkSwap(object o, RoutedEventArgs e)
	{
		if (ThinkNote != null)
		{
			ThinkNote.Text = ((ThinkDeep.IsChecked == true) ? Tongue.Of("Pensa prima di ogni passo: alcuni secondi in più ogni volta. Solo per compiti difficili.") : Tongue.Of("Agisce subito. Per le richieste lunghe prepara un piano mentre lavora."));
		}
	}

	private void Fill()
	{
		string voice = (_keys[Provider.Gemini].Length + _keys[Provider.OpenAI].Length > 0) ? Tongue.Of("Per ascoltarti usa la chiave Gemini o OpenAI che hai già messo.") : Tongue.Of("Per parlargli serve anche una chiave Gemini, che è gratuita: scegli Gemini, incollala e poi torna qui. Senza, puoi scrivergli.");
		About.Text = Now switch
		{
			Provider.OpenAI => Tongue.Of("Si paga a consumo: serve credito su platform.openai.com. L'abbonamento a ChatGPT non lo comprende."),
			Provider.Claude => Tongue.Of("Si paga a consumo su platform.claude.com, a parte rispetto all'abbonamento Claude.") + " " + voice,
			Provider.Other => Tongue.Of("Incolla la chiave di un'altra intelligenza artificiale: SkyTech capisce da solo di chi è e sceglie il modello.") + " " + voice,
			Provider.Local => Tongue.Of("Gratis, senza chiave e senza Internet: voce e schermo non escono dal PC. È più semplice degli altri: va bene per aprire, cliccare, scrivere e trovare i pulsanti, meno per i lavori lunghi."),
			_ => Tongue.Of("Voce e schermo in diretta. Ha un piano gratuito con un numero limitato di sessioni al giorno, ma lì Google può usare voce e schermate per migliorare i suoi prodotti. Con il piano a pagamento no.")
		};
		KeyBox.Visibility = (Now == Provider.Local) ? Visibility.Collapsed : Visibility.Visible;
		Here.Visibility = (Now == Provider.Local) ? Visibility.Visible : Visibility.Collapsed;
		if (Now == Provider.Local)
		{
			State();
		}
		KeyLink.Visibility = (Now == Provider.Other) ? Visibility.Collapsed : Visibility.Visible;
		Address.Text = _address;
		string model = _models[Now];
		ApiKey.Password = _keys[Now];
		_models[Now] = model;
		Model.Text = model;
		Recognise();
	}

	/// <summary>Con "Altro" dice di chi è la chiave; se non si capisce lo chiede, perché provarla a caso la darebbe ad altre aziende.</summary>
	private void Recognise()
	{
		(Provider Provider, Service? Service)? found = (Now == Provider.Other) ? Services.Find(_keys[Now]) : null;
		Found.Text = (found != null) ? Tongue.Of("Chiave riconosciuta: {0}", found.Value.Service?.Name ?? found.Value.Provider.ToString()) : "";
		Found.Visibility = (found == null) ? Visibility.Collapsed : Visibility.Visible;
		if (Now == Provider.Other)
		{
			string right = found?.Service?.Address ?? ((_address == _guessed) ? "" : _address);
			_guessed = found?.Service?.Address ?? "";
			if (right != _address)
			{
				Address.Text = right;
			}
		}
		bool ask = Now == Provider.Other && found == null && (_keys[Now].Length >= 10 || _address.Length > 0);
		Where.Visibility = ask ? Visibility.Visible : Visibility.Collapsed;
		foreach (RadioButton choice in Known.Children)
		{
			choice.IsChecked = (string)choice.Tag == _address;
		}
	}

	/// <summary>Dice a che punto è l'intelligenza artificiale di questo PC.</summary>
	private async void State()
	{
		if (!Prepare.IsEnabled)
		{
			return;
		}
		HereNote.Text = Tongue.Of("Controllo…");
		try
		{
			bool runs = await Ollama.WakeAsync(_open.Token);
			if (!Prepare.IsEnabled)
			{
				return;
			}
			GetOllama.Visibility = runs ? Visibility.Collapsed : Visibility.Visible;
			HereNote.Text = !runs ? Tongue.Of("Serve Ollama, un programma gratuito. Installalo, poi premi Prepara.")
				: ((_here.Model.Length == 0) ? Tongue.Of("Ollama è pronto. Premi Prepara: scarica i modelli una volta sola, fino a 4 GB.")
				: ((_here.Ear.Length > 0) ? Tongue.Of("Pronto: funziona anche senza Internet.") : Tongue.Of("Pronto, ma solo scrivendo: la voce non ha risposto. Aggiorna Ollama e premi di nuovo Prepara.")));
		}
		catch (OperationCanceledException)
		{
		}
	}

	private async void PrepareHere(object o, RoutedEventArgs e)
	{
		Prepare.IsEnabled = false;
		Problem.Text = "";
		string failed = "";
		try
		{
			HereNote.Text = Tongue.Of("Preparo…");
			if (await Ollama.WakeAsync(_open.Token))
			{
				GetOllama.Visibility = Visibility.Collapsed;
				using Local local = new Local(log: Store.Log);
				_here = await local.PrepareAsync(_models[Provider.Local], (string what, double done) => Dispatcher.BeginInvoke(() =>
				{
					HereBar.Visibility = Visibility.Visible;
					HereBar.Value = done;
					HereBar.IsIndeterminate = what.Length == 0;
					HereNote.Text = (what.Length == 0) ? Tongue.Of("Scaricato. Provo la voce: può volerci un minuto…") : (Tongue.Of("Scarico {0}", what) + $" {done:P0}");
				}), _open.Token);
				_models[Provider.Local] = _here.Model;
				if (Now == Provider.Local)
				{
					Model.Text = _here.Model;
				}
			}
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex) when (ex is HttpRequestException || ex is System.IO.IOException || ex is System.Text.Json.JsonException)
		{
			Store.Log("modelli sul PC: " + ex.Message);
			failed = ex.Message;
		}
		// Gli ultimi avanzamenti sono ancora in coda: lo stato va scritto dopo.
		await Dispatcher.InvokeAsync(() =>
		{
			HereBar.IsIndeterminate = false;
			HereBar.Visibility = Visibility.Collapsed;
			Prepare.IsEnabled = true;
			State();
			Problem.Text = (failed.Length > 0) ? Tongue.Of("Non riuscito: {0}", failed) : "";
		}, System.Windows.Threading.DispatcherPriority.Background);
	}

	private void OpenOllama(object o, RoutedEventArgs e)
	{
		Process.Start(new ProcessStartInfo("https://ollama.com/download/windows")
		{
			UseShellExecute = true
		});
	}

	private void OpenKeyPage(object o, RoutedEventArgs e)
	{
		Process.Start(new ProcessStartInfo(Now switch
		{
			Provider.OpenAI => "https://platform.openai.com/api-keys",
			Provider.Claude => "https://platform.claude.com/settings/keys",
			_ => "https://aistudio.google.com/apikey"
		})
		{
			UseShellExecute = true
		});
	}

	private void SaveAll(object o, RoutedEventArgs e)
	{
		Provider chosen = Now;
		if (chosen == Provider.Other && Services.Find(_keys[chosen])?.Provider is Provider owner && owner != Provider.Other)
		{
			// Chiave di uno dei tre famosi incollata in "Altro".
			_keys[owner] = _keys[Provider.Other];
			_keys[Provider.Other] = "";
			chosen = owner;
		}
		if (chosen == Provider.Local && (_here.Model.Length == 0 || _models[chosen] != _here.Model))
		{
			Problem.Text = Tongue.Of(Prepare.IsEnabled ? "Prima premi Prepara." : "Sto ancora preparando: aspetta che finisca.");
			return;
		}
		bool local = chosen == Provider.Local || chosen == Provider.Other && Uri.TryCreate(_address, UriKind.Absolute, out Uri? home) && home.IsLoopback;
		if (_keys[chosen].Length < 10 && !local)
		{
			Problem.Text = Tongue.Of("Incolla la chiave API per continuare.");
			ApiKey.Focus();
			return;
		}
		// Fuori dal PC la chiave viaggia solo cifrata.
		if (chosen == Provider.Other && !local && !_address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			Problem.Text = Tongue.Of("Scegli di chi è la chiave, oppure scrivi l'indirizzo del servizio (https://…).");
			return;
		}
		try
		{
			if (Keyboard.Parse(Hot.Text.Replace(" ", "")).Length < 2)
			{
				throw new FormatException();
			}
		}
		catch (Exception)
		{
			Problem.Text = Tongue.Of("Scorciatoia non valida. Esempio: ctrl+alt+space");
			Hot.Focus();
			return;
		}
		_s.Provider = chosen;
		_s.GeminiKeyProtected = Store.Protect(_keys[Provider.Gemini]);
		_s.OpenAIKeyProtected = Store.Protect(_keys[Provider.OpenAI]);
		_s.ClaudeKeyProtected = Store.Protect(_keys[Provider.Claude]);
		_s.OtherKeyProtected = Store.Protect(_keys[Provider.Other]);
		_s.GeminiModel = Kept(Provider.Gemini, _s.GeminiModel);
		_s.OpenAIModel = Kept(Provider.OpenAI, _s.OpenAIModel);
		_s.ClaudeModel = Kept(Provider.Claude, _s.ClaudeModel);
		_s.OtherAddress = _address;
		_s.OtherModel = _models[Provider.Other];
		_s.LocalModel = _here.Model;
		_s.LocalEar = _here.Ear;
		_s.Speed = ((Slow.IsChecked != true) ? ((Mid.IsChecked == true) ? Speed.Equilibrata : Speed.Veloce) : Speed.Calma);
		_s.Thinking = ((ThinkDeep.IsChecked == true) ? Thinking.Ragionato : Thinking.Veloce);
		_s.PlainSetup = false;
		_s.Languages = Spoken.Text.Trim();
		_s.Ui = Tongue.Now;
		_s.GuideOnly = Guides.IsChecked == true;
		_s.OwnPointer = OwnPointer.IsChecked == true;
		_s.StartWithMic = MicOn.IsChecked == true;
		_s.SpeakReplies = Speak.IsChecked == true;
		_s.Detail = Detail.IsChecked == true;
		if (!string.IsNullOrWhiteSpace(AppName.Text))
		{
			_s.Name = AppName.Text.Trim();
		}
		_s.Hotkey = Hot.Text.Replace(" ", "").ToLowerInvariant();
		_s.CustomInstructions = Custom.Text.Trim();
		Store.Save(_s);
		DialogResult = true;
	}

	private string Kept(Provider p, string old)
	{
		return (_models[p].Length > 0) ? _models[p] : old;
	}
}
