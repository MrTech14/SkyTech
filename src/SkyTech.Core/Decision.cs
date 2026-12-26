namespace SkyTech.Core;

/// <param name="Sends">Vero se il passo invia un messaggio in una chat: prima di inviare si controlla che sia quella giusta.</param>
public sealed record Decision(Verdict Verdict, string Reason = "", bool Sends = false, string Kind = "", bool Assistant = false);
