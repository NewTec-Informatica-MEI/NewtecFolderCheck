// Newtec Folder Check — lista de arquivos "ignorados" na tela Faltantes (persistente).
using System.Linq;
using System.Text.Json;
using VDF.Core.Utils;

namespace VDF.Core {
	/// <summary>
	/// Guarda os caminhos que o usuário marcou como "Ignorar" na lista de faltantes, para que
	/// não voltem a aparecer nas próximas comparações. Fica em IgnoredMissing.json ao lado das configurações.
	/// </summary>
	public sealed class IgnoredMissingStore {
		readonly string file;
		readonly HashSet<string> paths = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
		readonly object gate = new();

		public IgnoredMissingStore(string? filePath = null) {
			file = filePath ?? System.IO.Path.Combine(CoreUtils.SettingsFolder, "IgnoredMissing.json");
			Load();
		}

		public int Count { get { lock (gate) return paths.Count; } }
		public bool Contains(string path) { lock (gate) return paths.Contains(path); }

		public void Add(string path) { lock (gate) { if (paths.Add(path)) Save(); } }
		public void Clear() { lock (gate) { paths.Clear(); Save(); } }

		void Load() {
			try {
				if (!File.Exists(file)) return;
				var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(file));
				if (list != null) foreach (var p in list) paths.Add(p);
			}
			catch (Exception) { /* arquivo corrompido: começa vazio */ }
		}

		void Save() {
			try {
				string tmp = file + ".tmp";
				File.WriteAllText(tmp, JsonSerializer.Serialize(paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList()));
				File.Move(tmp, file, overwrite: true);
			}
			catch (Exception) { /* sem permissão de escrita: vale só nesta sessão */ }
		}
	}
}
