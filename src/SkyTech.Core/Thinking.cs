namespace SkyTech.Core;

public enum Thinking
{
	/// <summary>Il modello dal vivo reagisce subito; per le richieste lunghe un secondo modello prepara un piano in parallelo.</summary>
	Veloce,
	/// <summary>Il modello dal vivo ragiona prima di agire: secondi in più a ogni passo.</summary>
	Ragionato
}
