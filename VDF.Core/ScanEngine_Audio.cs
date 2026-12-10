// Newtec Folder Check — modo "Áudios": localizar músicas iguais por impressão digital do áudio.
// Baseado no Video Duplicate Finder (AGPL-3.0). Mantém a licença do projeto original.

using System.Collections.Concurrent;
using System.Linq;
using VDF.Core.FFTools;
using VDF.Core.Utils;
using VDF.Core.ViewModels;

namespace VDF.Core {
	public sealed partial class ScanEngine {

		/// <summary>True enquanto uma varredura de áudio (músicas) está em curso.</summary>
		volatile bool audioMode;

		/// <summary>
		/// Varredura de músicas: enumera arquivos de áudio das pastas incluídas, extrai a impressão
		/// digital do áudio (Chromaprint) de cada um e agrupa as faixas que são a mesma gravação,
		/// mesmo em formatos/bitrates diferentes. O resultado vai para <see cref="Duplicates"/>,
		/// igual à varredura de vídeo, então a tela de revisão e a de Faltantes funcionam igual.
		/// </summary>
		public async void StartAudioScan() {
			try {
				audioMode = true;
				PrepareAudioScan();
				SearchTimer.Start();
				ElapsedTimer.Start();
				Logger.Instance.BeginSession(T("Log.SessionScan"));
				Logger.Instance.Info("Audio scan: building file list...");
				await BuildFileList(cancelationTokenSource.Token);
				FilesEnumerated?.Invoke(this, new EventArgs());
				if (!cancelationTokenSource.IsCancellationRequested)
					await GatherAudioInfos();
				lock (checkpointLock)
					DatabaseUtils.SaveDatabase();
				BuildingHashesDone?.Invoke(this, new EventArgs());
				if (!cancelationTokenSource.IsCancellationRequested)
					await Task.Run(ScanForAudioDuplicates, cancelationTokenSource.Token);
				if (cancelationTokenSource.IsCancellationRequested) {
					AbortScanOnError(new OperationCanceledException());
					return;
				}
				SearchTimer.Stop();
				ElapsedTimer.Stop();
				HighlightBestMatches();
				lock (checkpointLock)
					DatabaseUtils.SaveDatabase();
				isScanning = false;
				ScanDone?.Invoke(this, new EventArgs());
				Logger.Instance.Info(T("Log.ScanDone"));
			}
			catch (Exception ex) {
				AbortScanOnError(ex);
			}
			finally {
				audioMode = false;
			}
		}

		void PrepareAudioScan() {
			ResetExcludedLogging();
			if (!Settings.UseNativeFfmpegBinding && !FFmpegExists)
				throw new FFNotFoundException("Cannot find FFmpeg");
			if (!FFprobeExists)
				throw new FFNotFoundException("Cannot find FFprobe");
			CancelAllTasks();
			FfmpegEngine.HardwareAccelerationMode = Settings.HardwareAccelerationMode;
			FfmpegEngine.CustomFFArguments = Settings.CustomFFArguments;
			FfmpegEngine.UseNativeBinding = Settings.UseNativeFfmpegBinding;
			DatabaseUtils.CustomDatabaseFolder = Settings.CustomDatabaseFolder;
			DatabaseUtils.InvalidateDatabaseFolder();
			ScanCrashJournal.Initialize(DatabaseUtils.GetDatabaseFolderPath());
			Duplicates.Clear();
			ElapsedTimer.Reset();
			SearchTimer.Reset();
			NormalizeScanPaths();
			isScanning = true;
		}

		/// <summary>Lê a duração de cada faixa e extrai a impressão digital do áudio (em paralelo).</summary>
		Task GatherAudioInfos() => Task.Run(() => {
			var entries = DatabaseUtils.Database
				.Where(e => FileUtils.IsAudioExtension(Path.GetExtension(e.Path)) &&
							!InvalidEntry(e, out _, out _) && File.Exists(e.Path))
				.ToList();
			foreach (var e in DatabaseUtils.Database) e.invalid = true;
			Logger.Instance.Info($"Audio scan: {entries.Count:N0} audio file(s) to analyze.");
			InitProgress(Math.Max(entries.Count, 1), T("Scan.Stage.AudioFingerprint"));
			int degree = Settings.MaxDegreeOfParallelism > 0 ? Settings.MaxDegreeOfParallelism : Environment.ProcessorCount;
			try {
				Parallel.ForEach(entries, new ParallelOptions {
					CancellationToken = cancelationTokenSource.Token,
					MaxDegreeOfParallelism = degree
				}, entry => {
					if (!pauseTokenSource.TryWaitWhilePaused(cancelationTokenSource.Token)) return;
					try {
						if (entry.mediaInfo == null) {
							MediaInfo? info = FFProbeEngine.GetMediaInfo(entry.Path, Settings.ExtendedFFToolsLogging);
							if (info == null) {
								entry.Flags.Set(EntryFlags.MetadataError);
								return;
							}
							entry.mediaInfo = info;
						}
						entry.Flags.Set(EntryFlags.MetadataError, false);
						if (entry.AudioFingerprint == null ||
							(entry.AudioFingerprint.Length == 0 && Settings.AlwaysRetryFailedSampling && entry.Flags.Has(EntryFlags.AudioFingerprintError))) {
							ReportProgress(entry.Path, T("Scan.Stage.AudioFingerprint"));
							ExtractAudioFingerprint(entry, cancelationTokenSource.Token);
						}
						entry.invalid = entry.AudioFingerprint == null;
					}
					finally {
						IncrementProgress(entry.Path);
					}
				});
			}
			catch (OperationCanceledException) { }
		});

		/// <summary>
		/// Compara as impressões digitais de todas as faixas (par a par, só entre durações
		/// parecidas) e junta em grupos as que passam do limite de similaridade.
		/// </summary>
		internal void ScanForAudioDuplicates() {
			var tracks = DatabaseUtils.Database
				.Where(e => !e.invalid && FileUtils.IsAudioExtension(Path.GetExtension(e.Path)) &&
							!e.Flags.Has(EntryFlags.SilentAudioTrack) &&
							e.AudioFingerprint != null && e.AudioFingerprint.Length >= 2 &&
							!IsSilentFingerprint(e.AudioFingerprint))
				.OrderByDescending(e => e.mediaInfo?.Duration ?? TimeSpan.Zero)
				.ToList();
			Logger.Instance.Info($"Audio scan: comparing {tracks.Count:N0} track(s)...");
			if (tracks.Count < 2) return;

			float threshold = Math.Clamp(Settings.AudioPercent, 50f, 100f) / 100f;
			double minRatio = Math.Clamp(Settings.AudioMinRatio, 0.1, 1.0);
			var matches = new ConcurrentBag<(int a, int b, float sim)>();
			InitProgress(tracks.Count - 1, T("Scan.Stage.PartialCompare"));
			try {
				Parallel.For(0, tracks.Count - 1, new ParallelOptions {
					CancellationToken = cancelationTokenSource.Token,
					MaxDegreeOfParallelism = MatchingParallelDegree
				}, i => {
					if (!pauseTokenSource.TryWaitWhilePaused(cancelationTokenSource.Token)) return;
					double durI = (tracks[i].mediaInfo?.Duration ?? TimeSpan.Zero).TotalSeconds;
					if (durI >= 1.0) {
						for (int j = i + 1; j < tracks.Count; j++) {
							if (cancelationTokenSource.IsCancellationRequested) break;
							double durJ = (tracks[j].mediaInfo?.Duration ?? TimeSpan.Zero).TotalSeconds;
							if (durJ / durI < minRatio) break; // lista em ordem decrescente: o resto só piora
							if (!PassesFolderMatchGate(tracks[i], tracks[j])) continue;
							uint[] fi = tracks[i].AudioFingerprint!, fj = tracks[j].AudioFingerprint!;
							var (sim, _) = fi.Length >= fj.Length
								? SlidingWindowCompare(fj, fi, threshold)
								: SlidingWindowCompare(fi, fj, threshold);
							if (sim >= threshold)
								matches.Add((i, j, sim));
						}
					}
					IncrementProgress(Path.GetFileName(tracks[i].Path));
				});
			}
			catch (OperationCanceledException) { return; }

			// componentes conectados (União-Busca): A~B e B~C => A, B, C no mesmo grupo
			int[] parent = Enumerable.Range(0, tracks.Count).ToArray();
			int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
			float[] bestSim = new float[tracks.Count];
			foreach (var (a, b, sim) in matches) {
				parent[Find(a)] = Find(b);
				if (sim > bestSim[a]) bestSim[a] = sim;
				if (sim > bestSim[b]) bestSim[b] = sim;
			}
			foreach (var comp in Enumerable.Range(0, tracks.Count).GroupBy(Find).Where(g => g.Count() > 1)) {
				Guid gid = Guid.NewGuid();
				bool first = true;
				foreach (int idx in comp.OrderBy(i => i)) { // índice menor = faixa mais longa
					float diff = first ? 0f : 1f - bestSim[idx];
					Duplicates.Add(new DuplicateItem(tracks[idx], diff, gid, DuplicateFlags.AudioMatched));
					first = false;
				}
			}
			Logger.Instance.Info($"Audio scan: {matches.Count:N0} matching pair(s), {Duplicates.Select(d => d.GroupId).Distinct().Count():N0} group(s).");
		}
	}
}
