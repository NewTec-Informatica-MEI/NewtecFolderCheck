// Newtec Folder Check — tela "Localizar Faltantes": o que tem numa(s) pasta(s) e não existe na(s) outra(s).
// Baseado no Video Duplicate Finder (AGPL-3.0). Mantém a licença do projeto original.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using ReactiveUI;
using VDF.Core;
using VDF.Core.Utils;
using VDF.GUI.Data;
using VDF.GUI.Utils;
using VDF.GUI.Views;

namespace VDF.GUI.ViewModels {

	public enum MissingDirection { AtoB, BtoA, Both }

	/// <summary>Uma linha da lista de faltantes.</summary>
	public sealed class MissingRowVM : ReactiveObject {
		public MissingRowVM(MissingFile file, string destFolder, bool isReverse) {
			File = file;
			DestFolder = destFolder;
			IsReverse = isReverse;
			SizeText = file.Size.BytesToString();
			DurationText = file.IsImage || file.Duration == TimeSpan.Zero ? string.Empty : file.Duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
		}
		public MissingFile File { get; }
		/// <summary>Pasta para onde "Copiar" envia este arquivo.</summary>
		public string DestFolder { get; }
		public bool IsReverse { get; }
		public string Name => File.FileName;
		public string RelativePath => File.RelativePath;
		bool _PossibleDismissed;
		public bool HasPossibleMatch => File.PossibleMatchInB != null && !_PossibleDismissed;
		public void DismissPossible() { _PossibleDismissed = true; this.RaisePropertyChanged(nameof(HasPossibleMatch)); }
		public string PossibleTip => File.PossibleMatchInB == null ? string.Empty : string.Format(App.Lang["Missing.PossibleInB"], System.IO.Path.GetFileName(File.PossibleMatchInB));
		public string SizeText { get; }
		public string DurationText { get; }
		bool _Copied;
		public bool Copied {
			get => _Copied;
			set { this.RaiseAndSetIfChanged(ref _Copied, value); this.RaisePropertyChanged(nameof(CanCopy)); }
		}
		public bool CanCopy => !Copied;
	}

	public sealed class UnanalyzedRowVM {
		public UnanalyzedRowVM(UnanalyzedFile f) { Path = f.Path; Reason = f.Reason; Name = System.IO.Path.GetFileName(f.Path); }
		public string Path { get; }
		public string Name { get; }
		public string Reason { get; }
	}

	public sealed class PresentRowVM {
		public PresentRowVM(PresentFile f) {
			NameA = Path.GetFileName(f.PathInA);
			NameB = Path.GetFileName(f.PathInB);
			SimilarityText = f.Similarity.ToString("0.0", CultureInfo.InvariantCulture) + "%";
			PathB = f.PathInB;
		}
		public string NameA { get; }
		public string NameB { get; }
		public string PathB { get; }
		public string SimilarityText { get; }
	}

	public partial class MainWindowVM {
		// Quando não é null, a varredura em curso é a de "Faltantes" e não a das pastas das Configurações.
		IReadOnlyList<string>? scanIncludeOverride;
		bool missingScanActive;
		MissingDirection missingScanDirection;
		bool missingScanAudio;
		List<string> missingScanSources = new();
		List<string> missingScanTargets = new();
		readonly IgnoredMissingStore ignoredMissing = new();

		public ObservableCollection<string> MissingSourceFolders { get; } = new();
		public ObservableCollection<string> MissingTargetFolders { get; } = new();

		MissingDirection _MissingDirection = MissingDirection.AtoB;
		public bool MissingDirAtoB {
			get => _MissingDirection == MissingDirection.AtoB;
			set { if (value) SetMissingDirection(MissingDirection.AtoB); }
		}
		public bool MissingDirBtoA {
			get => _MissingDirection == MissingDirection.BtoA;
			set { if (value) SetMissingDirection(MissingDirection.BtoA); }
		}
		public bool MissingDirBoth {
			get => _MissingDirection == MissingDirection.Both;
			set { if (value) SetMissingDirection(MissingDirection.Both); }
		}
		void SetMissingDirection(MissingDirection d) {
			if (_MissingDirection == d) return;
			_MissingDirection = d;
			this.RaisePropertyChanged(nameof(MissingDirAtoB));
			this.RaisePropertyChanged(nameof(MissingDirBtoA));
			this.RaisePropertyChanged(nameof(MissingDirBoth));
		}

		string _MissingSummary = string.Empty;
		public string MissingSummary {
			get => _MissingSummary;
			set => this.RaiseAndSetIfChanged(ref _MissingSummary, value);
		}
		bool _HasMissingReport;
		public bool HasMissingReport {
			get => _HasMissingReport;
			set { this.RaiseAndSetIfChanged(ref _HasMissingReport, value); RaiseViewModeChanged(); }
		}
		bool _ShowUnanalyzedList;
		/// <summary>false = lista dos que faltam; true = lista dos arquivos que não puderam ser analisados.</summary>
		public bool ShowUnanalyzedList {
			get => _ShowUnanalyzedList;
			set { this.RaiseAndSetIfChanged(ref _ShowUnanalyzedList, value); RaiseViewModeChanged(); }
		}
		public bool ShowMissingForwardPanel => ShowMissingForward && !ShowUnanalyzedList;
		public bool ShowMissingReversePanel => ShowMissingReverse && !ShowUnanalyzedList;
		public bool ShowUnanalyzedPanel => HasMissingReport && ShowUnanalyzedList;
		public ObservableCollection<UnanalyzedRowVM> UnanalyzedItems { get; } = new();
		public string MissingViewMissingText => string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.ViewMissing"], MissingItems.Count + MissingReverseItems.Count);
		public string MissingViewUnanalyzedText => string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.ViewUnanalyzed"], UnanalyzedItems.Count);
		void RaiseViewModeChanged() {
			this.RaisePropertyChanged(nameof(ShowMissingForwardPanel));
			this.RaisePropertyChanged(nameof(ShowMissingReversePanel));
			this.RaisePropertyChanged(nameof(ShowUnanalyzedPanel));
			this.RaisePropertyChanged(nameof(MissingViewMissingText));
			this.RaisePropertyChanged(nameof(MissingViewUnanalyzedText));
		}
		public ReactiveCommand<Unit, Unit> ShowMissingViewCommand => ReactiveCommand.Create(() => { ShowUnanalyzedList = false; });
		public ReactiveCommand<Unit, Unit> ShowUnanalyzedViewCommand => ReactiveCommand.Create(() => { ShowUnanalyzedList = true; });
		public ReactiveCommand<UnanalyzedRowVM, Unit> OpenUnanalyzedCommand => ReactiveCommand.Create<UnanalyzedRowVM>(row => OpenPath(row.Path));
		public ReactiveCommand<UnanalyzedRowVM, Unit> RevealUnanalyzedCommand => ReactiveCommand.Create<UnanalyzedRowVM>(row => RevealPath(row.Path));
		string _MissingForwardCopyInfo = string.Empty;
		public string MissingForwardCopyInfo {
			get => _MissingForwardCopyInfo;
			set => this.RaiseAndSetIfChanged(ref _MissingForwardCopyInfo, value);
		}
		string _MissingReverseCopyInfo = string.Empty;
		public string MissingReverseCopyInfo {
			get => _MissingReverseCopyInfo;
			set => this.RaiseAndSetIfChanged(ref _MissingReverseCopyInfo, value);
		}
		bool _ShowMissingForward;
		public bool ShowMissingForward {
			get => _ShowMissingForward;
			set { this.RaiseAndSetIfChanged(ref _ShowMissingForward, value); RaiseViewModeChanged(); }
		}
		bool _ShowMissingReverse;
		public bool ShowMissingReverse {
			get => _ShowMissingReverse;
			set { this.RaiseAndSetIfChanged(ref _ShowMissingReverse, value); RaiseViewModeChanged(); }
		}
		public bool MissingForwardEmpty => MissingItems.Count == 0;
		public bool MissingReverseEmpty => MissingReverseItems.Count == 0;

		public ObservableCollection<MissingRowVM> MissingItems { get; } = new();
		public ObservableCollection<MissingRowVM> MissingReverseItems { get; } = new();
		public ObservableCollection<PresentRowVM> PresentItems { get; } = new();

		void RaiseMissingEmptyChanged() {
			this.RaisePropertyChanged(nameof(MissingForwardEmpty));
			this.RaisePropertyChanged(nameof(MissingReverseEmpty));
			RaiseViewModeChanged();
		}

		// ---------- pastas ----------
		async Task AddMissingFolders(ObservableCollection<string> target) {
			var paths = await PickerDialogUtils.OpenDialogPicker(new FolderPickerOpenOptions {
				AllowMultiple = true,
				Title = App.Lang["Dialog.SelectFolder"]
			});
			if (paths == null) return;
			foreach (var p in paths)
				if (!target.Contains(p, PathComparer.ForCurrentPlatform))
					target.Add(p);
		}

		public ReactiveCommand<Unit, Unit> AddMissingSourceFolderCommand => ReactiveCommand.CreateFromTask(() => AddMissingFolders(MissingSourceFolders));
		public ReactiveCommand<Unit, Unit> AddMissingTargetFolderCommand => ReactiveCommand.CreateFromTask(() => AddMissingFolders(MissingTargetFolders));
		public ReactiveCommand<string, Unit> RemoveMissingSourceFolderCommand => ReactiveCommand.Create<string>(p => MissingSourceFolders.Remove(p));
		public ReactiveCommand<string, Unit> RemoveMissingTargetFolderCommand => ReactiveCommand.Create<string>(p => MissingTargetFolders.Remove(p));

		// ---------- comparar ----------
		public ReactiveCommand<Unit, Unit> CompareMissingFoldersCommand => ReactiveCommand.CreateFromTask(async () => {
			if (IsBusy || IsScanning) return;
			if (MissingFilesAnalyzer.Validate(MissingSourceFolders.ToList(), MissingTargetFolders.ToList()) is { } problem) {
				await MessageBoxService.Show(problem);
				return;
			}
			if (Duplicates.Count > 0 &&
				await MessageBoxService.Show(App.Lang["Missing.ConfirmReplace"], MessageBoxButtons.Yes | MessageBoxButtons.No) != MessageBoxButtons.Yes)
				return;

			MissingItems.Clear();
			MissingReverseItems.Clear();
			PresentItems.Clear();
			HasMissingReport = false;
			MissingSummary = string.Empty;
			UnanalyzedItems.Clear();
			ShowUnanalyzedList = false;

			missingScanSources = MissingSourceFolders.ToList();
			missingScanTargets = MissingTargetFolders.ToList();
			missingScanDirection = _MissingDirection;
			missingScanAudio = ScanKindAudio;
			scanIncludeOverride = missingScanSources.Concat(missingScanTargets).Distinct(PathComparer.ForCurrentPlatform).ToList();
			missingScanActive = true;
			// A tela de progresso do scanner aparece na visão principal.
			ActiveShellView = ShellView.Main;
			StartScanCommand.Execute("FullScan").Subscribe();
			// Se a varredura nem começou (ex.: faltou ffmpeg e o usuário cancelou), volta para cá.
			await Task.Delay(1500);
			if (!IsScanning && !IsBusy && missingScanActive) {
				missingScanActive = false;
				scanIncludeOverride = null;
				ActiveShellView = ShellView.Missing;
			}
		});

		void HandleMissingScanAborted() {
			missingScanActive = false;
			scanIncludeOverride = null;
			IsScanning = false;
			IsBusy = false;
			IsReadyToCompare = false;
			IsGathered = false;
			ScanDrives.Clear();
			ActiveShellView = ShellView.Missing;
		}

		void HandleMissingScanDone() {
			var sources = missingScanSources;
			var targets = missingScanTargets;
			var direction = missingScanDirection;
			bool audio = missingScanAudio;
			missingScanActive = false;
			scanIncludeOverride = null;
			IsScanning = false;
			IsBusy = false;
			IsReadyToCompare = false;
			IsGathered = false;
			RemainingTime = TimeSpan.Zero.Format();
			ScanProgressValue = 0;
			ScanDrives.Clear();

			var dupes = Scanner.Duplicates.ToList();
			Scanner.Duplicates.Clear();

			MissingItems.Clear();
			MissingReverseItems.Clear();
			PresentItems.Clear();
			var summary = new List<string>();
			var unanalyzed = new List<UnanalyzedFile>();
			var snap = new MissingSnapshot();

			if (direction is MissingDirection.AtoB or MissingDirection.Both) {
				var fwd = MissingFilesAnalyzer.Analyze(sources, targets, dupes, audio);
				foreach (var m in fwd.Missing.Where(m => !ignoredMissing.Contains(m.Path)))
					MissingItems.Add(new MissingRowVM(m, targets[0], isReverse: false));
				foreach (var p in fwd.Present) PresentItems.Add(new PresentRowVM(p));
				snap.Forward.AddRange(fwd.Missing); snap.Present.AddRange(fwd.Present);
				snap.ForwardTotal = fwd.TotalInA; snap.ForwardPresent = fwd.Present.Count; snap.ForwardUnanalyzed = fwd.Unanalyzed.Count;
				unanalyzed.AddRange(fwd.Unanalyzed);
				summary.Add(string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.SummaryForward"],
					fwd.TotalInA, fwd.Present.Count, MissingItems.Count, fwd.Unanalyzed.Count));
				MissingForwardCopyInfo = string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.CopyDest"], targets[0]);
			}
			if (direction is MissingDirection.BtoA or MissingDirection.Both) {
				var rev = MissingFilesAnalyzer.Analyze(targets, sources, dupes, audio);
				foreach (var m in rev.Missing.Where(m => !ignoredMissing.Contains(m.Path)))
					MissingReverseItems.Add(new MissingRowVM(m, sources[0], isReverse: true));
				unanalyzed.AddRange(rev.Unanalyzed);
				snap.Reverse.AddRange(rev.Missing);
				snap.ReverseTotal = rev.TotalInA; snap.ReversePresent = rev.Present.Count; snap.ReverseUnanalyzed = rev.Unanalyzed.Count;
				summary.Add(string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.SummaryReverse"],
					rev.TotalInA, rev.Present.Count, MissingReverseItems.Count, rev.Unanalyzed.Count));
				MissingReverseCopyInfo = string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.CopyDest"], sources[0]);
			}

			ShowMissingForward = direction is MissingDirection.AtoB or MissingDirection.Both;
			ShowMissingReverse = direction is MissingDirection.BtoA or MissingDirection.Both;
			MissingSummary = string.Join("\n", summary);
			UnanalyzedItems.Clear();
			foreach (var u in unanalyzed.DistinctBy(u => u.Path))
				UnanalyzedItems.Add(new UnanalyzedRowVM(u));
			ShowUnanalyzedList = false;
			HasMissingReport = true;
			RaiseMissingEmptyChanged();
			snap.Unanalyzed.AddRange(unanalyzed.DistinctBy(u => u.Path));
			SaveMissingResult(snap, sources.ToList(), targets.ToList(), direction, audio);
			ActiveShellView = ShellView.Missing;
		}

		// ---------- ações por item: Abrir / Copiar / Ignorar ----------
		/// <summary>Aviso de licença (AGPL-3.0): discreto, mas disponível dentro do programa.</summary>
		public ReactiveCommand<Unit, Unit> ShowLicenseCommand => ReactiveCommand.CreateFromTask(async () => {
			string file = Path.Combine(CoreUtils.CurrentFolder, "LICENSE.txt");
			await MessageBoxService.Show(App.Lang["License.Notice"] + (File.Exists(file) ? Environment.NewLine + Environment.NewLine + file : string.Empty));
		});

		static void OpenPath(string path) {
			try {
				Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
			}
			catch (Exception ex) {
				_ = MessageBoxService.Show(ex.Message);
			}
		}

		static void RevealPath(string path) {
			try {
				if (OperatingSystem.IsWindows())
					Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"/select,\"{path}\"", UseShellExecute = true });
				else
					Process.Start(new ProcessStartInfo { FileName = Path.GetDirectoryName(path)!, UseShellExecute = true });
			}
			catch (Exception ex) {
				_ = MessageBoxService.Show(ex.Message);
			}
		}

		public ReactiveCommand<MissingRowVM, Unit> OpenMissingCommand => ReactiveCommand.Create<MissingRowVM>(row => OpenPath(row.File.Path));

		public ReactiveCommand<MissingRowVM, Unit> RevealMissingCommand => ReactiveCommand.Create<MissingRowVM>(row => RevealPath(row.File.Path));

		public ReactiveCommand<PresentRowVM, Unit> OpenPresentInBCommand => ReactiveCommand.Create<PresentRowVM>(row => {
			try {
				Process.Start(new ProcessStartInfo { FileName = row.PathB, UseShellExecute = true });
			}
			catch (Exception ex) {
				_ = MessageBoxService.Show(ex.Message);
			}
		});

		public ReactiveCommand<MissingRowVM, Unit> CopyMissingCommand => ReactiveCommand.CreateFromTask<MissingRowVM>(async row => {
			try {
				string dest = await Task.Run(() => MissingFilesAnalyzer.CopyToFolderB(row.File, row.DestFolder));
				row.Copied = true;
				Logger.Instance.Info($"Copiado: {dest}");
			}
			catch (Exception ex) {
				await MessageBoxService.Show(string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.CopyFailed"], ex.Message));
			}
		});

		/// <summary>Abre a comparação de quadros A x B; o usuário diz se é a mesma obra.</summary>
		public ReactiveCommand<MissingRowVM, Unit> ComparePossibleCommand => ReactiveCommand.CreateFromTask<MissingRowVM>(async row => {
			var f = row.File;
			if (f.PossibleMatchInB == null) return;
			var win = new PossibleMatchWindow(f.Path, f.Duration.TotalSeconds, f.PossibleMatchInB, f.PossibleMatchInBSeconds) { Icon = ApplicationHelpers.MainWindow.Icon };
			string? answer = await win.ShowDialog<string?>(ApplicationHelpers.MainWindow);
			if (answer == "same") {
				ignoredMissing.Add(f.Path);
				(row.IsReverse ? MissingReverseItems : MissingItems).Remove(row);
				RaiseMissingEmptyChanged();
			}
			else if (answer == "different")
				row.DismissPossible();
		});

		/// <summary>"Copiar para…": escolhe a pasta de destino; a cópia mantém datas de criação/modificação.</summary>
		public ReactiveCommand<MissingRowVM, Unit> CopyMissingToCommand => ReactiveCommand.CreateFromTask<MissingRowVM>(async row => {
			var paths = await PickerDialogUtils.OpenDialogPicker(new FolderPickerOpenOptions {
				AllowMultiple = false,
				Title = App.Lang["Missing.CopyToTitle"]
			});
			if (paths == null || paths.Count == 0) return;
			try {
				string dest = await Task.Run(() => MissingFilesAnalyzer.CopyToChosenFolder(row.File.Path, paths[0]));
					row.Copied = true;
				Logger.Instance.Info($"Copiado: {dest}");
				await MessageBoxService.Show(string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.CopiedTo"], dest));
			}
			catch (Exception ex) {
				await MessageBoxService.Show(string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.CopyFailed"], ex.Message));
			}
		});

		/// <summary>Esconde o arquivo da lista e lembra a escolha (não volta nas próximas comparações).</summary>
		public ReactiveCommand<MissingRowVM, Unit> IgnoreMissingCommand => ReactiveCommand.Create<MissingRowVM>(row => {
			ignoredMissing.Add(row.File.Path);
			(row.IsReverse ? MissingReverseItems : MissingItems).Remove(row);
			RaiseMissingEmptyChanged();
		});

		public ReactiveCommand<Unit, Unit> ClearIgnoredMissingCommand => ReactiveCommand.CreateFromTask(async () => {
			int n = ignoredMissing.Count;
			ignoredMissing.Clear();
			await MessageBoxService.Show(string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.IgnoredCleared"], n));
		});

		public ReactiveCommand<string, Unit> CopyAllMissingCommand => ReactiveCommand.CreateFromTask<string>(async which => {
			var list = which == "reverse" ? MissingReverseItems : MissingItems;
			var pending = list.Where(i => !i.Copied).ToList();
			if (pending.Count == 0) return;
			long total = pending.Sum(i => i.File.Size);
			string dest = pending[0].DestFolder;
			if (await MessageBoxService.Show(
					string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.ConfirmCopyAll"], pending.Count, total.BytesToString(), dest),
					MessageBoxButtons.Yes | MessageBoxButtons.No) != MessageBoxButtons.Yes)
				return;
			int ok = 0, failed = 0;
			IsBusy = true;
			try {
				foreach (var row in pending) {
					IsBusyOverlayText = $"{ok + failed + 1}/{pending.Count}: {row.Name}";
					try {
						await Task.Run(() => MissingFilesAnalyzer.CopyToFolderB(row.File, row.DestFolder));
						row.Copied = true;
						ok++;
					}
					catch (Exception ex) {
						failed++;
						Logger.Instance.Info($"Falha ao copiar {row.File.Path}: {ex.Message}");
					}
				}
			}
			finally {
				IsBusy = false;
				IsBusyOverlayText = string.Empty;
			}
			await MessageBoxService.Show(string.Format(CultureInfo.CurrentCulture, App.Lang["Missing.CopyAllDone"], ok, failed));
		});
	}
}
