// Newtec Folder Check — comando "audio-duplicates": músicas iguais por impressão digital do áudio.
using System.CommandLine;
using VDF.Core;

namespace VDF.CLI.Commands {
	internal static class AudioCommand {
		internal static Command Build() {
			var cmd = new Command("audio-duplicates", "Encontra músicas/áudios iguais nas pastas indicadas (--include), mesmo em formatos diferentes.");
			SharedOptions.AddScanOptions(cmd);
			var pct = new Option<float>("--audio-percent") { Description = "Similaridade mínima (50-100) para duas faixas serem a mesma. Padrão: 88.", DefaultValueFactory = _ => 88f };
			cmd.Options.Add(pct);
			cmd.SetAction(async (parseResult, ct) => {
				var engine = new ScanEngine();
				engine.Settings = ScanRunner.LoadOrCreateSettings(parseResult.GetValue(SharedOptions.SettingsFile));
				SharedOptions.ApplyToSettings(engine.Settings, parseResult);
				engine.Settings.AudioPercent = parseResult.GetValue(pct);
				if (engine.Settings.IncludeList.Count == 0) {
					Console.Error.WriteLine("Erro: informe pelo menos uma pasta com --include.");
					return 1;
				}
				ScanRunner.WireProgress(engine);
				var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				engine.ScanDone += (_, _) => tcs.TrySetResult();
				engine.ScanAborted += (_, _) => tcs.TrySetCanceled();
				ct.Register(() => { engine.Stop(); tcs.TrySetCanceled(); });
				engine.StartAudioScan();
				await tcs.Task;
				int groups = 0;
				foreach (var g in engine.Duplicates.GroupBy(d => d.GroupId)) {
					groups++;
					Console.WriteLine($"GRUPO {groups}:");
					foreach (var d in g.OrderBy(x => x.Similarity == 0 ? 0 : 1).ThenByDescending(x => x.Similarity))
						Console.WriteLine($"   {Path.GetFileName(d.Path)}  ({d.Duration.ToString(@"mm\:ss")}, {d.SizeLong / 1024} KB, similaridade {d.Similarity:0.0}%)");
				}
				Console.WriteLine($"Grupos de músicas iguais: {groups}");
				return 0;
			});
			return cmd;
		}
	}
}
