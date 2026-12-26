using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using SkyTech.Core;

namespace SkyTech.App;

/// <summary>Traduce i testi scritti nelle finestre. Ricorda l'originale, così la lingua si può cambiare a finestra aperta.</summary>
public static class Translate
{
	private static readonly ConditionalWeakTable<DependencyObject, Dictionary<string, string>> Origin = new ConditionalWeakTable<DependencyObject, Dictionary<string, string>>();

	public static void Apply(DependencyObject o)
	{
		if (o is Window w)
		{
			w.Title = Word(o, "title", w.Title);
		}
		if (o is FrameworkElement e)
		{
			if (e.ToolTip is string tip)
			{
				e.ToolTip = Word(o, "tip", tip);
			}
			string name = AutomationProperties.GetName(e);
			if (name.Length > 0)
			{
				AutomationProperties.SetName(e, Word(o, "name", name));
			}
		}
		switch (o)
		{
		case TextBlock t when t.Inlines.FirstInline is not Hyperlink:
			t.Text = Word(o, "text", t.Text);
			return;
		case Run r:
			r.Text = Word(o, "text", r.Text);
			return;
		case ContentControl { Content: string content } c:
			c.Content = Word(o, "text", content);
			return;
		}
		foreach (DependencyObject child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>().ToArray())
		{
			Apply(child);
		}
	}

	public static FlowDirection Way(string t)
	{
		return Tongue.Rtl(t) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
	}

	private static string Word(DependencyObject o, string slot, string now)
	{
		Dictionary<string, string> words = Origin.GetOrCreateValue(o);
		if (!words.TryGetValue(slot, out string? it))
		{
			if (!Tongue.Knows(now))
			{
				return now;
			}
			words[slot] = it = now;
		}
		return Tongue.Of(it);
	}
}
