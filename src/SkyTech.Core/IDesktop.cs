using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SkyTech.Core;

public interface IDesktop
{
	(int Left, int Top, int Width, int Height) Screen { get; }

	Frame Capture();

	Task<Frame> SettleAsync(CancellationToken ct);

	/// <summary>Mostra il puntatore di SkyTech in un punto, senza muovere il mouse vero.</summary>
	void Point(int x, int y);

	Task MoveAsync(int x, int y, CancellationToken ct);

	Task ClickAsync(int x, int y, string button, int count, CancellationToken ct);

	Task DragAsync(int x, int y, int toX, int toY, CancellationToken ct);

	Task ScrollAsync(int x, int y, string direction, int amount, CancellationToken ct);

	Task TypeAsync(string text, CancellationToken ct);

	Task PressAsync(string keys, CancellationToken ct);

	Task<string> OpenAsync(string target, CancellationToken ct);

	/// <summary>Fa partire o ferma video e musica. È lo stato voluto, non un tasto: ripeterlo non cambia niente. Falso se nessun lettore risponde.</summary>
	/// <param name="here">Vero per guardare solo il lettore della finestra davanti.</param>
	Task<bool> MediaAsync(bool play, bool here, CancellationToken ct);

	/// <summary>Il volume del PC: up, down, mute, unmute o un numero da 0 a 100. Restituisce il livello di adesso, o vuoto se non riesce.</summary>
	string Volume(string to);

	/// <summary>Il nome esatto dell'app installata, o l'indirizzo del sito, se si riconosce senza dubbi; altrimenti null.</summary>
	string? Known(string name);

	/// <summary>Titolo della finestra davanti se è aperta come amministratore e SkyTech no: Windows non lascia cliccare né scrivere lì.</summary>
	string? Locked();

	/// <summary>Falso se Windows mostra una schermata protetta, come il blocco o una richiesta di permesso.</summary>
	bool Awake();

	Target TargetAt(int x, int y);

	Target Focused();

	Task<IReadOnlyList<UiElement>> ElementsAsync(CancellationToken ct);

	void Draw(IReadOnlyList<Mark> marks);

	void ClearMarks();
}
