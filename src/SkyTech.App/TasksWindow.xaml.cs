using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SkyTech.Core;

namespace SkyTech.App;

public partial class TasksWindow : Window
{
	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private readonly List<Plan> _plans;

	private readonly Action _changed;

	private readonly Action<Plan> _now;

	public TasksWindow(List<Plan> plans, Action changed, Action<Plan> now)
	{
		InitializeComponent();
		_plans = plans;
		_changed = changed;
		_now = now;
		Translate.Apply(this);
		Root.FlowDirection = (Tongue.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
		using (RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey))
		{
			WithWindows.IsChecked = run?.GetValue("SkyTech") != null;
		}
		Fill();
	}

	public void Fill()
	{
		Plan? brief = _plans.FirstOrDefault((Plan p) => p.Mode == "brief" && p.Every.Length > 0);
		Brief.IsChecked = brief != null;
		if (brief != null || At.Text.Length == 0)
		{
			At.Text = brief?.Next.ToString("H:mm") ?? "8:30";
		}
		List<Plan> list = _plans.Where((Plan p) => p != brief).OrderBy((Plan p) => p.Next).ToList();
		Empty.Visibility = ((list.Count == 0) ? Visibility.Visible : Visibility.Collapsed);
		Rows.Children.Clear();
		foreach (Plan plan in list)
		{
			Rows.Children.Add(Row(plan));
		}
	}

	private UIElement Row(Plan plan)
	{
		DockPanel row = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		StackPanel buttons = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
		};
		if (plan.Mode != "remind")
		{
			buttons.Children.Add(Press("Fallo ora", () => _now(plan)));
		}
		buttons.Children.Add(Press("Elimina", () =>
		{
			_plans.Remove(plan);
			_changed();
		}));
		DockPanel.SetDock(buttons, Dock.Right);
		row.Children.Add(buttons);
		string what = (plan.Mode == "brief") ? Tongue.Of("Riepilogo del mattino") : plan.What;
		StackPanel text = new StackPanel();
		text.Children.Add(new TextBlock
		{
			Text = what,
			TextWrapping = TextWrapping.Wrap,
			FlowDirection = Translate.Way(what)
		});
		text.Children.Add(new TextBlock
		{
			Text = ((plan.Mode == "remind") ? (Tongue.Of("Promemoria") + ", ") : "") + Plans.When(plan),
			Foreground = (Brush)FindResource("Haze"),
			FontSize = 13.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		});
		row.Children.Add(text);
		return row;
	}

	private Button Press(string word, Action act)
	{
		Button button = new Button
		{
			Content = Tongue.Of(word),
			Style = (Style)FindResource("Small"),
			Margin = new Thickness(7.0, 0.0, 0.0, 0.0)
		};
		button.Click += (object _, RoutedEventArgs _) => act();
		return button;
	}

	private void AtKey(object o, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			BriefSwap(o, e);
		}
	}

	private void BriefSwap(object o, RoutedEventArgs e)
	{
		if (!TimeSpan.TryParseExact(At.Text.Trim().Replace('.', ':'), new[] { "h\\:mm", "hh\\:mm" }, CultureInfo.InvariantCulture, out TimeSpan at) || at.TotalHours >= 24.0)
		{
			BriefNote.Text = Tongue.Of("Ora non valida. Esempio: 8:30");
			return;
		}
		BriefNote.Text = Tongue.Of("Apre Gmail e Google Calendar nel browser, li legge senza toccare niente e ti dice che cosa conta oggi.");
		_plans.RemoveAll((Plan p) => p.Mode == "brief");
		if (Brief.IsChecked == true)
		{
			DateTime next = DateTime.Today + at;
			_plans.Add(new Plan
			{
				Id = _plans.Select((Plan p) => p.Id).DefaultIfEmpty(0).Max() + 1,
				Mode = "brief",
				Every = "day",
				Next = (next > DateTime.Now) ? next : next.AddDays(1.0)
			});
		}
		_changed();
	}

	private void Startup(object o, RoutedEventArgs e)
	{
		using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey);
		if (WithWindows.IsChecked == true)
		{
			run.SetValue("SkyTech", "\"" + Environment.ProcessPath + "\"");
		}
		else
		{
			run.DeleteValue("SkyTech", throwOnMissingValue: false);
		}
	}
}
