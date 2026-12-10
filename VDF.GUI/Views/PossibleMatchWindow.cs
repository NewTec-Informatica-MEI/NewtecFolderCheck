// Newtec Folder Check — janela "Parecido, não confirmado": mostra quadros do arquivo da A e do B lado a lado
// para o usuário decidir se é a mesma obra. Baseado no Video Duplicate Finder (AGPL-3.0).

using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using VDF.Core.FFTools;
using VDF.Core.Utils;
using VDF.GUI.Utils;

namespace VDF.GUI.Views {

	public sealed class PossibleMatchWindow : Window {
		static readonly double[] Fractions = { 0.2, 0.5, 0.8 };

		public PossibleMatchWindow(string pathA, double secondsA, string pathB, double secondsB) {
			Title = App.Lang["Missing.Cmp.Title"];
			Width = 900;
			Height = 640;
			CanResize = true;
			WindowStartupLocation = WindowStartupLocation.CenterOwner;
			Background = new SolidColorBrush(Color.Parse("#EAF2FC"));

			var root = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
			root.Children.Add(new TextBlock {
				Text = App.Lang["Missing.Cmp.Question"], FontSize = 15, FontWeight = FontWeight.Bold,
				Foreground = new SolidColorBrush(Color.Parse("#0B2E63")), TextWrapping = TextWrapping.Wrap
			});
			root.Children.Add(BuildRow("A", pathA, secondsA));
			root.Children.Add(BuildRow("B", pathB, secondsB));

			var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 14) };
			var same = new Button { Content = App.Lang["Missing.Cmp.Same"], Padding = new Thickness(14, 6) };
			var diff = new Button { Content = App.Lang["Missing.Cmp.Different"], Padding = new Thickness(14, 6) };
			var close = new Button { Content = App.Lang["Missing.Cmp.Close"], Padding = new Thickness(14, 6) };
			same.Click += (_, _) => Close("same");
			diff.Click += (_, _) => Close("different");
			close.Click += (_, _) => Close(null);
			buttons.Children.Add(same);
			buttons.Children.Add(diff);
			buttons.Children.Add(close);
			var dock = new DockPanel();
			DockPanel.SetDock(buttons, Dock.Bottom);
			dock.Children.Add(buttons);
			dock.Children.Add(new ScrollViewer { Content = root });
			Content = dock;
		}

		Control BuildRow(string label, string path, double seconds) {
			var panel = new StackPanel { Spacing = 4 };
			string info = path;
			try {
				var fi = new FileInfo(path);
				info = $"{label}: {fi.Name}   ·   {fi.Length.BytesToString()}   ·   {TimeSpan.FromSeconds(seconds):hh\\:mm\\:ss}";
			}
			catch { }
			panel.Children.Add(new TextBlock { Text = info, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(Color.Parse("#0B2E63")) });
			var frames = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
			foreach (double f in Fractions) {
				var img = new Image { Stretch = Stretch.Uniform, Width = 270, Height = 170 };
				frames.Children.Add(new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(4), Child = img });
				_ = LoadFrame(img, path, TimeSpan.FromSeconds(Math.Max(0, seconds * f)));
			}
			panel.Children.Add(frames);
			return panel;
		}

		static async Task LoadFrame(Image target, string path, TimeSpan position) {
			byte[]? jpg = await Task.Run(() => {
				try { return FfmpegEngine.ExtractThumbnailJpeg(path, position, 540); }
				catch { return null; }
			});
			if (jpg == null || jpg.Length == 0) return;
			await Dispatcher.UIThread.InvokeAsync(() => {
				using var ms = new MemoryStream(jpg);
				target.Source = new Bitmap(ms);
			});
		}
	}
}
