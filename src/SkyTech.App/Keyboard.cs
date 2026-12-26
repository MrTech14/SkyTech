using System;
using System.Collections.Generic;
using System.Linq;

namespace SkyTech.App;

public static class Keyboard
{
	private static readonly Dictionary<string, ushort> Names = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
	{
		["ctrl"] = 17,
		["control"] = 17,
		["alt"] = 18,
		["shift"] = 16,
		["maiusc"] = 16,
		["win"] = 91,
		["windows"] = 91,
		["meta"] = 91,
		["super"] = 91,
		["cmd"] = 91,
		["enter"] = 13,
		["return"] = 13,
		["invio"] = 13,
		["esc"] = 27,
		["escape"] = 27,
		["tab"] = 9,
		["space"] = 32,
		["spazio"] = 32,
		["backspace"] = 8,
		["delete"] = 46,
		["del"] = 46,
		["canc"] = 46,
		["insert"] = 45,
		["home"] = 36,
		["end"] = 35,
		["pageup"] = 33,
		["pagedown"] = 34,
		["left"] = 37,
		["up"] = 38,
		["right"] = 39,
		["down"] = 40,
		["arrowleft"] = 37,
		["arrowup"] = 38,
		["arrowright"] = 39,
		["arrowdown"] = 40,
		["printscreen"] = 44,
		["menu"] = 93,
		["apps"] = 93,
		["volumeup"] = 175,
		["volumedown"] = 174,
		["volumemute"] = 173,
		["mute"] = 173,
		["playpause"] = 179,
		["nexttrack"] = 176,
		["prevtrack"] = 177,
		["plus"] = 187,
		["minus"] = 189
	};

	public static ushort[] Parse(string combo)
	{
		return combo.Split('+', StringSplitOptions.RemoveEmptyEntries).Select(One).ToArray();
	}

	private static ushort One(string k)
	{
		k = k.Trim();
		if (Names.TryGetValue(k, out var value))
		{
			return value;
		}
		char c = k[0];
		bool flag = ((c == 'F' || c == 'f') ? true : false);
		if (flag && int.TryParse(k.AsSpan(1), out var result) && result >= 1 && result <= 24)
		{
			return (ushort)(111 + result);
		}
		if (k.Length == 1)
		{
			char c2 = char.ToUpperInvariant(k[0]);
			switch (c2)
			{
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case 'A':
			case 'B':
			case 'C':
			case 'D':
			case 'E':
			case 'F':
			case 'G':
			case 'H':
			case 'I':
			case 'J':
			case 'K':
			case 'L':
			case 'M':
			case 'N':
			case 'O':
			case 'P':
			case 'Q':
			case 'R':
			case 'S':
			case 'T':
			case 'U':
			case 'V':
			case 'W':
			case 'X':
			case 'Y':
			case 'Z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				return c2;
			}
			short num = Native.VkKeyScanW(k[0]);
			if (num != -1)
			{
				return (ushort)(num & 0xFF);
			}
		}
		throw new FormatException("unknown key: " + k);
	}
}
