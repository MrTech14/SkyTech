using System;
using System.Globalization;
using System.Text.Json.Nodes;

namespace SkyTech.Core;

public sealed record Step
{
	public string Do { get; set; } = "";

	public int? Id { get; set; }

	public double? X { get; set; }

	public double? Y { get; set; }

	/// <summary>Testo o descrizione di ciò che si vuole premere: con il nome si trova il punto giusto anche se la pagina si è mossa.</summary>
	public string? Name { get; set; }

	public double? ToX { get; set; }

	public double? ToY { get; set; }

	public string? Text { get; set; }

	public string? Keys { get; set; }

	public bool Enter { get; set; }

	public string? Direction { get; set; }

	public int Amount { get; set; } = 3;

	public int Ms { get; set; } = 300;

	/// <summary>Nome della conversazione aperta, quando il passo invia un messaggio.</summary>
	public string? To { get; set; }

	public string? Confirm { get; set; }

	/// <summary>Perché serve la conferma: pay, delete, shutdown. Non dipende dalla lingua.</summary>
	public string? Risk { get; set; }

	public static Step Parse(JsonNode node)
	{
		JsonObject jsonObject = (node as JsonObject) ?? throw new FormatException("ogni passo deve essere un oggetto");
		Step step = new Step
		{
			Do = (Str(jsonObject, "do") ?? throw new FormatException("manca 'do'")),
			Id = (int?)Num(jsonObject, "id"),
			X = Num(jsonObject, "x"),
			Y = Num(jsonObject, "y"),
			Name = Str(jsonObject, "name")?.Trim(),
			ToX = Num(jsonObject, "to_x"),
			ToY = Num(jsonObject, "to_y"),
			Text = Str(jsonObject, "text"),
			Keys = Str(jsonObject, "keys"),
			To = Str(jsonObject, "to")?.Trim()
		};
		Step step2 = step;
		string text = jsonObject["enter"]?.ToString();
		bool enter = ((text == "true" || text == "True") ? true : false);
		step2.Enter = enter;
		step.Direction = Str(jsonObject, "direction");
		step.Amount = Math.Clamp((int)(Num(jsonObject, "amount") ?? 3.0), 1, 30);
		step.Ms = Math.Clamp((int)(Num(jsonObject, "ms") ?? 300.0), 0, 5000);
		step.Risk = Str(jsonObject, "risk")?.Trim().ToLowerInvariant();
		step.Confirm = (string.IsNullOrWhiteSpace(Str(jsonObject, "confirm")) ? null : Str(jsonObject, "confirm"));
		return step;
	}

	private static string? Str(JsonObject o, string k)
	{
		return o[k]?.ToString();
	}

	private static double? Num(JsonObject o, string k)
	{
		if (!double.TryParse(o[k]?.ToString(), CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}
}
