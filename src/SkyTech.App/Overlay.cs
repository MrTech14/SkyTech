using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SkyTech.Core;

namespace SkyTech.App;

public sealed class Overlay : Window
{
	private readonly Canvas _marks = new Canvas();

	private readonly Canvas _root = new Canvas();

	private readonly Ellipse _halo = new Ellipse
	{
		Width = 44.0,
		Height = 44.0,
		StrokeThickness = 4.0,
		Visibility = Visibility.Hidden
	};

	/// <summary>Il puntatore di SkyTech: la stessa freccia dell'icona, azzurra, diversa da quella di Windows.</summary>
	private readonly Path _cursor = new Path
	{
		Data = Geometry.Parse("M1.5,1.5 L22,10 Q24,11 22,12 L13.8,15 L10.8,23 Q9.8,25 8.8,23 L0.6,3 Q0,0.8 1.5,1.5 Z"),
		Stroke = Brushes.White,
		StrokeThickness = 1.8,
		StrokeLineJoin = PenLineJoin.Round,
		Visibility = Visibility.Hidden
	};

	/// <summary>Contorno azzurro che si accende un attimo sull'elemento premuto.</summary>
	private readonly Border _edge = new Border
	{
		BorderThickness = new Thickness(2.5),
		CornerRadius = new CornerRadius(8.0),
		Opacity = 0.0
	};

	private Point _at;

	private readonly DispatcherTimer _fade = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1.2)
	};

	private readonly DispatcherTimer _expire = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(25L)
	};

	private readonly (int L, int T, int W, int H) _px;

	private readonly Brush _hot;

	private readonly Brush _night;

	private readonly Brush _cloud;

	public Overlay((int, int, int, int) screen)
	{
		_px = screen;
		_hot = (Brush)Application.Current.FindResource("Chute");
		_night = (Brush)Application.Current.FindResource("Night");
		_cloud = (Brush)Application.Current.FindResource("Cloud");
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = false;
		Topmost = true;
		ShowActivated = false;
		ResizeMode = ResizeMode.NoResize;
		IsHitTestVisible = false;
		Title = "SkyTech, segni";
		_halo.Stroke = _hot;
		_halo.Fill = new SolidColorBrush(Color.FromArgb(44, 108, 200, byte.MaxValue));
		_edge.BorderBrush = _hot;
		_edge.Background = new SolidColorBrush(Color.FromArgb(28, 108, 200, byte.MaxValue));
		_root.Children.Add(_edge);
		_root.Children.Add(_marks);
		_root.Children.Add(_halo);
		_cursor.Fill = (Brush)Application.Current.FindResource("Sky");
		_root.Children.Add(_cursor);
		Content = _root;
		_fade.Tick += (object? _, EventArgs _) =>
		{
			_halo.Visibility = Visibility.Hidden;
			_cursor.Visibility = Visibility.Hidden;
			_fade.Stop();
		};
		_expire.Tick += (object? _, EventArgs _) =>
		{
			Clear();
		};
		SourceInitialized += (object? _, EventArgs _) =>
		{
			nint handle = new WindowInteropHelper(this).Handle;
			Native.Ex(handle, 134217888);
			Native.HideFromCapture(handle);
			Native.SetWindowPos(handle, -1, _px.L, _px.T, _px.W, _px.H, 16u);
		};
	}

	private Point P(int x, int y)
	{
		DpiScale dpi = VisualTreeHelper.GetDpi(this);
		return new Point((double)(x - _px.L) / dpi.DpiScaleX, (double)(y - _px.T) / dpi.DpiScaleY);
	}

	public void Pointer(int x, int y, bool own)
	{
		Point point = P(x, y);
		_fade.Interval = TimeSpan.FromSeconds(own ? 4.0 : 1.2);
		if (own)
		{
			bool first = _cursor.Visibility != Visibility.Visible;
			Glide(LeftProperty, first ? point.X + 60.0 : _at.X, point.X);
			Glide(TopProperty, first ? point.Y + 60.0 : _at.Y, point.Y);
			_at = point;
			_cursor.Visibility = Visibility.Visible;
			_fade.Stop();
			_fade.Start();
			return;
		}
		Canvas.SetLeft(_halo, point.X - 22.0);
		Canvas.SetTop(_halo, point.Y - 22.0);
		_halo.Visibility = Visibility.Visible;
		_fade.Stop();
		_fade.Start();
	}

	public void Outline(int x, int y, int w, int h)
	{
		Point a = P(x, y);
		Point b = P(x + w, y + h);
		Canvas.SetLeft(_edge, a.X - 4.0);
		Canvas.SetTop(_edge, a.Y - 4.0);
		_edge.Width = b.X - a.X + 8.0;
		_edge.Height = b.Y - a.Y + 8.0;
		_edge.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(450.0))
		{
			BeginTime = TimeSpan.FromMilliseconds(450.0)
		});
		_edge.Opacity = 1.0;
	}

	private void Glide(DependencyProperty p, double from, double to)
	{
		DependencyProperty side = (p == LeftProperty) ? Canvas.LeftProperty : Canvas.TopProperty;
		_cursor.BeginAnimation(side, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 160.0 : 0.0))
		{
			EasingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			}
		});
	}

	public void Draw(IReadOnlyList<Mark> marks)
	{
		Clear();
		foreach (Mark mark in marks)
		{
			Point point = P(mark.X, mark.Y);
			Point point2 = P(mark.ToX, mark.ToY);
			Point point3 = new Point(point.X + 40.0, point.Y - 16.0);
			switch (mark.Shape)
			{
			case "arrow":
			{
				if (point2 == point)
				{
					point2 = point;
					point = new Point(point.X + 90.0, point.Y + 70.0);
					point3 = new Point(point.X + 8.0, point.Y - 6.0);
				}
				else
				{
					point3 = new Point(point.X + 8.0, point.Y + 6.0);
				}
				double num = Math.Atan2(point2.Y - point.Y, point2.X - point.X);
				Point point4 = new Point(point2.X - 18.0 * Math.Cos(num - 0.5), point2.Y - 18.0 * Math.Sin(num - 0.5));
				Point point5 = new Point(point2.X - 18.0 * Math.Cos(num + 0.5), point2.Y - 18.0 * Math.Sin(num + 0.5));
				Add(Geometry.Parse(FormattableString.Invariant($"M{point.X},{point.Y} L{point2.X},{point2.Y} M{point4.X},{point4.Y} L{point2.X},{point2.Y} L{point5.X},{point5.Y}")));
				break;
			}
			case "box":
				Add(new RectangleGeometry(new Rect(point, (point2 == point) ? new Point(point.X + 1.0, point.Y + 1.0) : point2), 8.0, 8.0));
				point3 = new Point(Math.Min(point.X, point2.X), Math.Max(point.Y, point2.Y) + 8.0);
				break;
			case "note":
				point3 = point;
				break;
			default:
				Add(new EllipseGeometry(point, 34.0, 34.0));
				break;
			}
			if (!string.IsNullOrWhiteSpace(mark.Text))
			{
				Border border = new Border
				{
					Background = _night,
					BorderBrush = _hot,
					BorderThickness = new Thickness(1.5),
					CornerRadius = new CornerRadius(10.0),
					Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
					MaxWidth = 340.0,
					Child = new TextBlock
					{
						Text = mark.Text,
						Foreground = _cloud,
						FontFamily = (FontFamily)Application.Current.FindResource("Body"),
						FontSize = 15.0,
						TextWrapping = TextWrapping.Wrap
					}
				};
				border.Measure(new Size(340.0, 600.0));
				Canvas.SetLeft(border, Math.Clamp(point3.X, 4.0, Math.Max(4.0, ActualWidth - border.DesiredSize.Width - 4.0)));
				Canvas.SetTop(border, Math.Clamp(point3.Y, 4.0, Math.Max(4.0, ActualHeight - border.DesiredSize.Height - 4.0)));
				_marks.Children.Add(border);
			}
		}
		_expire.Start();
	}

	private void Add(Geometry g)
	{
		_marks.Children.Add(new Path
		{
			Data = g,
			Stroke = _night,
			StrokeThickness = 9.0,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			StrokeLineJoin = PenLineJoin.Round,
			Opacity = 0.55
		});
		_marks.Children.Add(new Path
		{
			Data = g,
			Stroke = _hot,
			StrokeThickness = 5.0,
			StrokeStartLineCap = PenLineCap.Round,
			StrokeEndLineCap = PenLineCap.Round,
			StrokeLineJoin = PenLineJoin.Round
		});
	}

	public void Clear()
	{
		_marks.Children.Clear();
		_expire.Stop();
	}
}
