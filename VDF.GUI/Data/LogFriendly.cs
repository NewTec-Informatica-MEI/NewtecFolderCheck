// Newtec Folder Check — texto do Log na tela: sem termos técnicos de "motores".
// O arquivo de log em disco continua com o texto completo para diagnóstico.
using System;
using VDF.Core.Utils;

namespace VDF.GUI.Data {
	public static class LogFriendly {
		/// <summary>Devolve a entrada reescrita em linguagem simples, ou null para não mostrar a linha na tela.</summary>
		public static LogEntry? ForDisplay(LogEntry entry) {
			string m = entry.Message;
			if (m.StartsWith("Drive '", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Files in database", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("AI embeddings computed", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Finished gathering", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("Scanning for duplicates in", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Group statistics", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("Partial clip detection", StringComparison.OrdinalIgnoreCase) || m.StartsWith("AI partial detection", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("Prepare list of items", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Highlighting best", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("Found previously scanned", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Previously scanned files imported", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("Save scanned files to disk", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("Memory:", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Matching concurrency", StringComparison.OrdinalIgnoreCase) ||
				m.StartsWith("Matching settings", StringComparison.OrdinalIgnoreCase) || m.Contains("GC heap", StringComparison.OrdinalIgnoreCase))
				return null;
			if (m.Contains("switching to process mode", StringComparison.OrdinalIgnoreCase))
				return entry with { Message = string.Format(App.Lang["Log.Friendly.AltRead"], Between(m, '\'', '\'')) };
			if (m.Contains("Failed to retrieve graybytes", StringComparison.OrdinalIgnoreCase)) {
				int i = m.IndexOf("from:", StringComparison.OrdinalIgnoreCase);
				string file = i >= 0 ? m[(i + 5)..].Split('\r', '\n')[0].Trim() : string.Empty;
				return entry with { Message = string.Format(App.Lang["Log.Friendly.FrameFail"], file) };
			}
			if (m.Contains("Graybytes too dark", StringComparison.OrdinalIgnoreCase)) {
				int i = m.IndexOf(" of: ", StringComparison.OrdinalIgnoreCase);
				return entry with { Message = string.Format(App.Lang["Log.Friendly.TooDark"], i >= 0 ? m[(i + 5)..].Trim() : string.Empty) };
			}
			return entry;
		}

		static string Between(string s, char a, char b) {
			int i = s.IndexOf(a);
			if (i < 0) return string.Empty;
			int j = s.IndexOf(b, i + 1);
			return j < 0 ? string.Empty : s[(i + 1)..j];
		}
	}
}
