using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VDF.Core.Utils;

namespace VDF.GUI.Data {
	/// <summary>Um escaneamento pausado/interrompido que pode ser retomado ("Continuação").</summary>
	public sealed class PendingScan {
		public string Id { get; set; } = Guid.NewGuid().ToString("N");
		/// <summary>DupVideo, DupAudio, MissVideo ou MissAudio (mesmos nomes do menu inicial).</summary>
		public string Kind { get; set; } = "DupVideo";
		/// <summary>Pastas do escaneamento de duplicados.</summary>
		public List<string> Folders { get; set; } = new();
		/// <summary>Faltantes: pastas de origem (A) e destino (B) e o sentido (AtoB, BtoA, Both).</summary>
		public List<string> Sources { get; set; } = new();
		public List<string> Targets { get; set; } = new();
		public string Direction { get; set; } = "AtoB";
		public long Done { get; set; }
		public long Total { get; set; }
		public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
		/// <summary>Arquivo (em "Resultados") com a lista pronta de uma comparação de faltantes já concluída; vazio = escaneamento pausado.</summary>
		public string ResultFile { get; set; } = string.Empty;
		public int ResultMissing { get; set; }
		public int ResultPresent { get; set; }
		public bool IsResult => !string.IsNullOrEmpty(ResultFile);

		public bool IsMissing => Kind.StartsWith("Miss", StringComparison.Ordinal);
		public bool IsAudio => Kind.EndsWith("Audio", StringComparison.Ordinal);

		/// <summary>Todas as pastas envolvidas, sem repetição.</summary>
		public IEnumerable<string> AllFolders() =>
			(IsMissing ? Sources.Concat(Targets) : Folders).Distinct(StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>Lista pronta de "Localizar Faltantes", guardada em arquivo para reabrir depois sem escanear de novo.</summary>
	public sealed class MissingSnapshot {
		public List<VDF.Core.MissingFile> Forward { get; set; } = new();
		public List<VDF.Core.MissingFile> Reverse { get; set; } = new();
		public List<VDF.Core.PresentFile> Present { get; set; } = new();
		public List<VDF.Core.UnanalyzedFile> Unanalyzed { get; set; } = new();
		public int ForwardTotal { get; set; }
		public int ForwardPresent { get; set; }
		public int ForwardUnanalyzed { get; set; }
		public int ReverseTotal { get; set; }
		public int ReversePresent { get; set; }
		public int ReverseUnanalyzed { get; set; }
	}

	/// <summary>Guarda a lista de escaneamentos pendentes em PendingScans.json (pasta de dados do programa).</summary>
	public static class PendingScanStore {
		static readonly object Gate = new();
		static string FilePath => Path.Combine(CoreUtils.CurrentFolder, "PendingScans.json");

		public static List<PendingScan> Load() {
			lock (Gate) {
				try {
					if (!File.Exists(FilePath)) return new();
					return JsonSerializer.Deserialize(File.ReadAllText(FilePath), GuiJsonContext.Default.ListPendingScan) ?? new();
				}
				catch { return new(); }
			}
		}

		static void Write(List<PendingScan> list) {
			try {
				File.WriteAllText(FilePath, JsonSerializer.Serialize(list, GuiJsonContext.Default.ListPendingScan));
			}
			catch { /* sem permissão ou disco cheio: a continuação é um extra, não pode derrubar o programa */ }
		}

		public static void Upsert(PendingScan scan) {
			lock (Gate) {
				var list = Load();
				list.RemoveAll(s => s.Id == scan.Id);
				list.Insert(0, scan);
				Write(list);
			}
		}

		public static string ResultsFolder => Path.Combine(CoreUtils.CurrentFolder, "Resultados");

		public static void SaveSnapshot(string file, MissingSnapshot snap) {
			Directory.CreateDirectory(ResultsFolder);
			File.WriteAllText(Path.Combine(ResultsFolder, file), JsonSerializer.Serialize(snap, GuiJsonContext.Default.MissingSnapshot));
		}

		public static MissingSnapshot? LoadSnapshot(string file) {
			try { return JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(ResultsFolder, file)), GuiJsonContext.Default.MissingSnapshot); }
			catch { return null; }
		}

		public static void Remove(string id) {
			lock (Gate) {
				var list = Load();
				foreach (var s in list.Where(s => s.Id == id && s.IsResult))
					try { File.Delete(Path.Combine(ResultsFolder, s.ResultFile)); } catch { }
				if (list.RemoveAll(s => s.Id == id) > 0) Write(list);
			}
		}
	}
}
