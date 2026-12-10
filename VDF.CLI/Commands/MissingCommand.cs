// Newtec Folder Check — comando "missing": o que tem na pasta A e falta na pasta B.
using System.CommandLine;
using VDF.Core;

namespace VDF.CLI.Commands {
	internal static class MissingCommand {
		internal static Command Build() {
			var cmd = new Command("missing", "Lista os arquivos da pasta A que não existem (por conteúdo) na pasta B.");
			var folderA = new Option<string>("--folder-a") { Description = "Pasta A (origem).", Required = true };
			var folderB = new Option<string>("--folder-b") { Description = "Pasta B (destino).", Required = true };
			var copy = new Option<bool>("--copy-missing") { Description = "Copia os faltantes para a pasta B (nunca sobrescreve)." };
			SharedOptions.AddScanOptions(cmd);
			cmd.Options.Add(folderA);
			cmd.Options.Add(folderB);
			cmd.Options.Add(copy);

			cmd.SetAction(async (parseResult, ct) => {
				string a = parseResult.GetValue(folderA)!, b = parseResult.GetValue(folderB)!;
				if (MissingFilesAnalyzer.Validate(a, b) is { } problem) {
					Console.Error.WriteLine("Erro: " + problem);
					return 1;
				}
				var engine = new ScanEngine();
				engine.Settings = ScanRunner.LoadOrCreateSettings(parseResult.GetValue(SharedOptions.SettingsFile));
				SharedOptions.ApplyToSettings(engine.Settings, parseResult);
				engine.Settings.IncludeList.Clear();
				engine.Settings.IncludeList.Add(a);
				engine.Settings.IncludeList.Add(b);
				ScanRunner.WireProgress(engine);
				await ScanRunner.EnsureAiComponentsAsync(engine.Settings, ct);
				var duplicates = await ScanRunner.RunScanAndCompareAsync(engine, ct);

				var report = MissingFilesAnalyzer.Analyze(a, b, duplicates);
				Console.WriteLine($"Pasta A: {a}");
				Console.WriteLine($"Pasta B: {b}");
				Console.WriteLine($"Arquivos em A: {report.TotalInA} | já existem na B: {report.Present.Count} | FALTAM na B: {report.Missing.Count} | não analisados: {report.Unanalyzed.Count}");
				foreach (var m in report.Missing)
					Console.WriteLine($"FALTA  {m.RelativePath}  ({m.Size / 1024 / 1024} MB, {m.Duration.ToString(@"hh\:mm\:ss")})");
				foreach (var p in report.Present)
					Console.WriteLine($"TEM    {Path.GetFileName(p.PathInA)}  =  {Path.GetFileName(p.PathInB)}  ({p.Similarity:0.0}%)");
				foreach (var u in report.Unanalyzed)
					Console.WriteLine($"?      {u.Path}  ({u.Reason})");
				if (parseResult.GetValue(copy)) {
					foreach (var m in report.Missing)
						Console.WriteLine("COPIADO -> " + MissingFilesAnalyzer.CopyToFolderB(m, b));
				}
				return 0;
			});
			return cmd;
		}
	}
}
