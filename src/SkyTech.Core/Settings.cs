using System.Text.Json.Serialization;

namespace SkyTech.Core;

public sealed class Settings
{
	public string Name { get; set; } = "SkyTech";

	public Provider Provider { get; set; }

	public string GeminiModel { get; set; } = "gemini-live-1";

	public string OpenAIModel { get; set; } = "gpt-realtime-2.1";

	public string GeminiThinker { get; set; } = "gemini-4-argon";

	public string GeminiFinder { get; set; } = "gemini-3.5-flash-lite";

	public string OpenAIThinker { get; set; } = "gpt-6.2-sol";

	public string OpenAIFinder { get; set; } = "gpt-6-luna";

	/// <summary>Il più rapido di Claude: per agire conta più la velocità. I compiti lunghi li pianifica l'altro.</summary>
	public string ClaudeModel { get; set; } = "claude-haiku-5-5";

	public string ClaudeThinker { get; set; } = "claude-sonnet-5-6";

	public string OtherAddress { get; set; } = "";

	/// <summary>Vuoto: lo sceglie SkyTech fra quelli del servizio.</summary>
	public string OtherModel { get; set; } = "";

	/// <summary>Modello preparato su questo PC; vuoto se non è ancora stato preparato.</summary>
	public string LocalModel { get; set; } = "";

	/// <summary>Modello che trascrive la voce su questo PC; vuoto se qui non funziona.</summary>
	public string LocalEar { get; set; } = "";

	/// <summary>Quanto ragiona il modello dal vivo prima e durante le azioni.</summary>
	public Thinking Thinking { get; set; } = Thinking.Veloce;

	/// <summary>Versione del file: serve ad aggiornare i vecchi valori predefiniti.</summary>
	public int Version { get; set; }

	/// <summary>Lingua di menu e messaggi: it, en, ar. Non limita la lingua in cui si parla.</summary>
	public string Ui { get; set; } = "it";

	/// <summary>Facoltativo, testo libero: le lingue che la persona usa di più. Aiuta con accenti e dialetti.</summary>
	public string Languages { get; set; } = "";

	/// <summary>Vero se il servizio ha rifiutato le opzioni aggiuntive (ragionamento): vale fino alla chiusura dell'app.</summary>
	[JsonIgnore]
	public bool PlainSetup { get; set; }

	[JsonIgnore]
	public bool Reasons => Thinking == Thinking.Ragionato && !PlainSetup;

	/// <summary>Preme i pulsanti dall'interno delle app e mostra un puntatore suo: il mouse resta alla persona.</summary>
	public bool OwnPointer { get; set; } = true;

	public bool GuideOnly { get; set; }

	public Speed Speed { get; set; } = Speed.Veloce;

	/// <summary>Silenzio dopo il quale la frase è finita.</summary>
	[JsonIgnore]
	public int PauseMs => Speed switch
	{
		Speed.Veloce => 450,
		Speed.Equilibrata => 600,
		_ => 800,
	};

	/// <summary>Silenzio che basta a SkyTech per dire al servizio che la frase è finita; 0: decide il servizio.</summary>
	[JsonIgnore]
	public int EndMs => Speed switch
	{
		Speed.Veloce => 280,
		Speed.Equilibrata => 400,
		_ => 0,
	};

	public bool SpeakReplies { get; set; }

	public bool StartWithMic { get; set; } = true;

	public string Hotkey { get; set; } = "ctrl+alt+space";

	/// <summary>Scrive nel diario anche le frasi e i passi, per capire gli errori. Spento: solo tempi ed errori.</summary>
	public bool Detail { get; set; }

	public bool DetailAsked { get; set; }

	/// <summary>Ultimo testo lungo mostrato oggi: così "rispondi al secondo" si capisce anche in una sessione nuova.</summary>
	[JsonIgnore]
	public string Earlier { get; set; } = "";

	public int IdleMinutes { get; set; } = 3;

	public string CustomInstructions { get; set; } = "";

	public string GeminiKeyProtected { get; set; } = "";

	public string OpenAIKeyProtected { get; set; } = "";

	public string ClaudeKeyProtected { get; set; } = "";

	public string OtherKeyProtected { get; set; } = "";
}
