// Newtec Folder Check — comparação de pastas "A menos B".
// Baseado no Video Duplicate Finder (AGPL-3.0). Mantém a licença do projeto original.

using System.Linq;
using VDF.Core.Utils;
using VDF.Core.ViewModels;

namespace VDF.Core {

	/// <summary>Um arquivo da pasta A que não foi encontrado (por conteúdo) na pasta B.</summary>
	public sealed class MissingFile {
		public required string Path { get; init; }
		/// <summary>Caminho relativo à pasta A — usado para recriar a estrutura ao copiar.</summary>
		public required string RelativePath { get; init; }
		/// <summary>Pasta de origem (uma das pastas "A") de onde o arquivo veio.</summary>
		public string SourceRoot { get; init; } = string.Empty;
		public long Size { get; init; }
		public TimeSpan Duration { get; init; }
		public bool IsImage { get; init; }
		/// <summary>Arquivo da pasta B com nome e duração muito parecidos (provável mesma obra em outro encode/corte); null se não há.</summary>
		public string? PossibleMatchInB { get; init; }
		public double PossibleMatchInBSeconds { get; init; }
		public string FileName => System.IO.Path.GetFileName(Path);
	}

	/// <summary>Um arquivo da pasta A que existe também na B (mesmo conteúdo, visto pela IA/hash).</summary>
	public sealed class PresentFile {
		public required string PathInA { get; init; }
		public required string PathInB { get; init; }
		public float Similarity { get; init; }
	}

	/// <summary>Arquivo de A que não pôde ser analisado (corrompido/ilegível): não dá para afirmar se falta ou não.</summary>
	public sealed class UnanalyzedFile {
		public required string Path { get; init; }
		public required string Reason { get; init; }
	}

	public sealed class MissingFilesReport {
		public required string FolderA { get; init; }
		public required string FolderB { get; init; }
		public List<MissingFile> Missing { get; } = new();
		public List<PresentFile> Present { get; } = new();
		public List<UnanalyzedFile> Unanalyzed { get; } = new();
		public int TotalInA => Missing.Count + Present.Count + Unanalyzed.Count;
	}

	/// <summary>
	/// Calcula "o que tem na pasta A que falta na pasta B". Parte do resultado de uma varredura
	/// que incluiu A e B juntas: um arquivo de A está "presente" quando cai no mesmo grupo de
	/// duplicados de algum arquivo de B (mesma cena, mesmo com cortes, espelhamento ou
	/// qualidade diferente). Arquivo de A sem nenhum par em B é "faltante".
	/// </summary>
	public static class MissingFilesAnalyzer {

		public static bool IsUnder(string path, string folder) {
			string f = NormalizeFolder(folder);
			return path.StartsWith(f, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
		}

		static string NormalizeFolder(string folder) {
			string full = System.IO.Path.GetFullPath(folder);
			if (!full.EndsWith(System.IO.Path.DirectorySeparatorChar) && !full.EndsWith(System.IO.Path.AltDirectorySeparatorChar))
				full += System.IO.Path.DirectorySeparatorChar;
			return full;
		}

		/// <summary>Valida as duas pastas; devolve a mensagem de erro ou null se estiver tudo certo.</summary>
		public static string? Validate(string? folderA, string? folderB) =>
			Validate(string.IsNullOrWhiteSpace(folderA) ? Array.Empty<string>() : new[] { folderA },
				string.IsNullOrWhiteSpace(folderB) ? Array.Empty<string>() : new[] { folderB });

		/// <summary>Valida os dois conjuntos de pastas (origem e destino).</summary>
		public static string? Validate(IReadOnlyCollection<string> sources, IReadOnlyCollection<string> targets) {
			if (sources.Count == 0) return "Adicione pelo menos uma pasta de origem (A).";
			if (targets.Count == 0) return "Adicione pelo menos uma pasta de destino (B).";
			foreach (var f in sources.Concat(targets))
				if (string.IsNullOrWhiteSpace(f) || !Directory.Exists(f))
					return $"A pasta não existe: {f}";
			var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
			foreach (var sa in sources)
				foreach (var tb in targets) {
					string a = NormalizeFolder(sa), b = NormalizeFolder(tb);
					if (string.Equals(a, b, cmp))
						return $"A mesma pasta está na origem e no destino: {sa}";
					if (a.StartsWith(b, cmp) || b.StartsWith(a, cmp))
						return $"Uma pasta está dentro da outra: {sa} / {tb}";
				}
			return null;
		}

		/// <summary>Usa o banco de dados interno (arquivos já varridos) e os grupos do último compare.</summary>
		public static MissingFilesReport Analyze(string folderA, string folderB, IEnumerable<DuplicateItem> duplicates) =>
			Analyze(folderA, folderB, duplicates, DatabaseUtils.Database);

		public static MissingFilesReport Analyze(string folderA, string folderB, IEnumerable<DuplicateItem> duplicates, IEnumerable<FileEntry> scannedFiles) =>
			Analyze(new[] { folderA }, new[] { folderB }, duplicates, scannedFiles);

		public static MissingFilesReport Analyze(IReadOnlyList<string> sources, IReadOnlyList<string> targets, IEnumerable<DuplicateItem> duplicates, bool audio = false) =>
			Analyze(sources, targets, duplicates, DatabaseUtils.Database, audio);

		/// <summary>
		/// Origem = pastas "A" (uma ou mais); destino = pastas "B" (uma ou mais). Um arquivo da origem
		/// está presente quando cai no mesmo grupo de duplicados de qualquer arquivo do destino.
		/// </summary>
		public static MissingFilesReport Analyze(IReadOnlyList<string> sources, IReadOnlyList<string> targets, IEnumerable<DuplicateItem> duplicates, IEnumerable<FileEntry> scannedFiles, bool audio = false) {
			var report = new MissingFilesReport { FolderA = string.Join("; ", sources), FolderB = string.Join("; ", targets) };
			bool InSources(string path) => sources.Any(f => IsUnder(path, f));
			bool InTargets(string path) => targets.Any(f => IsUnder(path, f));

			var groups = new Dictionary<Guid, (List<DuplicateItem> A, List<DuplicateItem> B)>();
			foreach (var d in duplicates) {
				if (!groups.TryGetValue(d.GroupId, out var g))
					groups[d.GroupId] = g = (new List<DuplicateItem>(), new List<DuplicateItem>());
				if (InSources(d.Path)) g.A.Add(d);
				else if (InTargets(d.Path)) g.B.Add(d);
			}
			// Files of B the scan could not use (unreadable / nearly black) can never be matched: any A file that only
			// exists there would be listed as missing. Say so in the log instead of staying silent.
			int skippedInTargets = scannedFiles.Count(e => InTargets(e.Path) && e.Flags.Any(EntryFlags.MetadataError | EntryFlags.ThumbnailError | EntryFlags.TooDark));
			if (skippedInTargets > 0)
				Logger.Instance.Warn($"{skippedInTargets} file(s) in the destination folder(s) could not be analyzed and were not used for comparison; some files listed as missing may already exist there.");
			// Candidatos "provável cópia": arquivos de B utilizáveis, para sugerir pelo nome + duração quando o conteúdo não bateu.
			var targetCandidates = scannedFiles
				.Where(e => InTargets(e.Path) && FileUtils.IsAudioExtension(System.IO.Path.GetExtension(e.Path)) == audio && e.mediaInfo != null)
				.Select(e => (e.Path, Tokens: NameTokens(e.Path), Seconds: e.mediaInfo!.Duration.TotalSeconds))
				.ToList();
			var presentByPathA = new Dictionary<string, DuplicateItem>(
				OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
			foreach (var (_, g) in groups) {
				if (g.B.Count == 0) continue;
				var bestB = g.B.OrderByDescending(x => x.Similarity).First();
				foreach (var a in g.A)
					presentByPathA[a.Path] = bestB;
			}

			foreach (var entry in scannedFiles.Where(e => InSources(e.Path) && FileUtils.IsAudioExtension(System.IO.Path.GetExtension(e.Path)) == audio).OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)) {
				if (!File.Exists(entry.Path)) continue;
				if (presentByPathA.TryGetValue(entry.Path, out var match)) {
					report.Present.Add(new PresentFile { PathInA = entry.Path, PathInB = match.Path, Similarity = match.Similarity });
				}
				else if (entry.Flags.Any(EntryFlags.MetadataError | EntryFlags.ThumbnailError | EntryFlags.TooDark)) {
					report.Unanalyzed.Add(new UnanalyzedFile {
						Path = entry.Path,
						Reason = entry.Flags.Has(EntryFlags.TooDark) ? "Imagem escura demais para comparar" : "Não foi possível ler o arquivo"
					});
				}
				else {
					string root = sources.First(f => IsUnder(entry.Path, f));
					report.Missing.Add(new MissingFile {
						Path = entry.Path,
						SourceRoot = root,
						RelativePath = System.IO.Path.GetRelativePath(NormalizeFolder(root), entry.Path),
						Size = entry.FileSize,
						Duration = entry.mediaInfo?.Duration ?? TimeSpan.Zero,
						IsImage = entry.Flags.Has(EntryFlags.IsImage),
						PossibleMatchInB = FindPossibleMatch(entry, targetCandidates, out double possibleSeconds),
						PossibleMatchInBSeconds = possibleSeconds,
					});
				}
			}
			return report;
		}

		static readonly System.Text.RegularExpressions.Regex Bracketed = new(@"[\(\[][^\)\]]*[\)\]]", System.Text.RegularExpressions.RegexOptions.Compiled);

		/// <summary>Palavras do nome (sem extensão, acentos, textos entre parênteses/colchetes e pontuação).</summary>
		static HashSet<string> NameTokens(string path) {
			string name = Bracketed.Replace(System.IO.Path.GetFileNameWithoutExtension(path), " ").Normalize(System.Text.NormalizationForm.FormD);
			var sb = new System.Text.StringBuilder();
			foreach (char c in name) {
				if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
				sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
			}
			return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
		}

		/// <summary>Sugestão (não decisão): arquivo de B com nome quase igual e duração até ~6% diferente.</summary>
		static string? FindPossibleMatch(FileEntry a, List<(string Path, HashSet<string> Tokens, double Seconds)> candidates, out double bestSeconds) {
			bestSeconds = 0;
			if (a.mediaInfo == null || a.Flags.Has(EntryFlags.IsImage)) return null;
			var ta = NameTokens(a.Path);
			double sa = a.mediaInfo.Duration.TotalSeconds;
			if (ta.Count < 2 || sa <= 0) return null;
			string? best = null; double bestScore = 0;
			foreach (var c in candidates) {
				if (c.Tokens.Count < 2 || Math.Abs(c.Seconds - sa) > sa * 0.06) continue;
				double overlap = (double)ta.Count(t => c.Tokens.Contains(t)) / Math.Min(ta.Count, c.Tokens.Count);
				if (overlap >= 0.75 && overlap > bestScore) { best = c.Path; bestScore = overlap; bestSeconds = c.Seconds; }
			}
			return best;
		}

		/// <summary>
		/// Copia um arquivo para uma pasta escolhida (direto nela, sem recriar subpastas), mantendo datas de
		/// criação/modificação/acesso e atributos. Nunca sobrescreve: acrescenta " (2)", " (3)"... Devolve o caminho criado.
		/// </summary>
		public static string CopyToChosenFolder(string source, string destFolder) {
			Directory.CreateDirectory(destFolder);
			string dest = System.IO.Path.Combine(destFolder, System.IO.Path.GetFileName(source));
			if (File.Exists(dest)) {
				string name = System.IO.Path.GetFileNameWithoutExtension(dest), ext = System.IO.Path.GetExtension(dest);
				for (int i = 2; File.Exists(dest); i++)
					dest = System.IO.Path.Combine(destFolder, $"{name} ({i}){ext}");
			}
			File.Copy(source, dest, overwrite: false);
			try {
				var info = new FileInfo(source);
				File.SetAttributes(dest, FileAttributes.Normal);
				File.SetCreationTimeUtc(dest, info.CreationTimeUtc);
				File.SetLastWriteTimeUtc(dest, info.LastWriteTimeUtc);
				File.SetLastAccessTimeUtc(dest, info.LastAccessTimeUtc);
				File.SetAttributes(dest, info.Attributes);
			}
			catch { /* datas já vêm do File.Copy; ajuste fino é só reforço */ }
			return dest;
		}

		/// <summary>
		/// Copia um arquivo faltante para a pasta B recriando a subpasta de origem.
		/// Nunca sobrescreve: se o nome já existir, acrescenta " (2)", " (3)"... Devolve o caminho criado.
		/// </summary>
		public static string CopyToFolderB(MissingFile file, string folderB) {
			string dest = System.IO.Path.Combine(NormalizeFolder(folderB), file.RelativePath);
			string? dir = System.IO.Path.GetDirectoryName(dest);
			if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			if (File.Exists(dest)) {
				string name = System.IO.Path.GetFileNameWithoutExtension(dest), ext = System.IO.Path.GetExtension(dest);
				for (int i = 2; File.Exists(dest); i++)
					dest = System.IO.Path.Combine(dir ?? string.Empty, $"{name} ({i}){ext}");
			}
			File.Copy(file.Path, dest, overwrite: false);
			return dest;
		}
	}
}
