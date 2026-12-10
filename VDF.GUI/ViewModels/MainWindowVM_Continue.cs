// Newtec Folder Check — "Continuação": escaneamentos pausados/interrompidos que podem ser retomados.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using ReactiveUI;
using VDF.GUI.Data;
using VDF.GUI.Utils;
using VDF.GUI.Views;

namespace VDF.GUI.ViewModels {
	public partial class MainWindowVM {

		/// <summary>Id da sessão em andamento (nova, ou a que está sendo retomada).</summary>
		string? activePendingId;
		/// <summary>Preenchido por "Continuar" antes de iniciar, para a retomada reaproveitar a mesma sessão.</summary>
		string? resumePendingId;

		public ObservableCollection<PendingScanRowVM> PendingScans { get; } = new();
		public bool HasPendingScans => PendingScans.Count > 0;
		public bool ShowNavContinue => HasPendingScans && !IsScanning && ActiveShellView != ShellView.Continue;
		public bool IsShellContinueVisible => ActiveShellView == ShellView.Continue;
		public string PendingCountText => PendingScans.Count.ToString();

		public void RefreshPendingScans() {
			PendingScans.Clear();
			foreach (var s in PendingScanStore.Load())
				PendingScans.Add(new PendingScanRowVM(s));
			this.RaisePropertyChanged(nameof(HasPendingScans));
			this.RaisePropertyChanged(nameof(ShowNavContinue));
			this.RaisePropertyChanged(nameof(PendingCountText));
		}

		static string KindOf(bool missing, bool audio) =>
			(missing ? "Miss" : "Dup") + (audio ? "Audio" : "Video");

		/// <summary>Chamado quando um escaneamento começa: registra (ou reaproveita) a sessão pendente.</summary>
		void BeginPendingTracking() {
			try {
				var scan = new PendingScan {
					Id = resumePendingId ?? Guid.NewGuid().ToString("N"),
					Kind = KindOf(missingScanActive, ScanKindAudio),
				};
				resumePendingId = null;
				if (missingScanActive) {
					scan.Sources = missingScanSources.ToList();
					scan.Targets = missingScanTargets.ToList();
					scan.Direction = missingScanDirection.ToString();
				}
				else
					scan.Folders = SettingsFile.Instance.Includes.ToList();
				activePendingId = scan.Id;
				PendingScanStore.Upsert(scan);
				RefreshPendingScans();
			}
			catch { }
		}

		/// <summary>Grava o andamento atual (pausar, parar, fechar o programa).</summary>
		public void SavePendingProgress() {
			if (activePendingId == null || !IsScanning) return;
			try {
				var scan = PendingScanStore.Load().FirstOrDefault(s => s.Id == activePendingId);
				if (scan == null) return;
				scan.Done = Convert.ToInt64(ScanProgressValue);
				scan.Total = Convert.ToInt64(ScanProgressMaxValue);
				scan.UpdatedUtc = DateTime.UtcNow;
				PendingScanStore.Upsert(scan);
			}
			catch { }
		}

		/// <summary>O escaneamento terminou normalmente: a sessão não é mais pendente.</summary>
		void CompletePendingTracking() {
			if (activePendingId == null) return;
			try { PendingScanStore.Remove(activePendingId); } catch { }
			activePendingId = null;
			RefreshPendingScans();
		}

		/// <summary>Parou ou foi interrompido: a sessão continua na lista.</summary>
		void SuspendPendingTracking() {
			SavePendingProgress();
			activePendingId = null;
			RefreshPendingScans();
		}

		/// <summary>Guarda a lista pronta de faltantes na Continuação (some só quando o usuário descartar).</summary>
		void SaveMissingResult(MissingSnapshot snap, List<string> sources, List<string> targets, MissingDirection direction, bool audio) {
			try {
				string kind = KindOf(true, audio);
				foreach (var old in PendingScanStore.Load().Where(s => s.IsResult && s.Kind == kind && s.Direction == direction.ToString()
						&& s.Sources.SequenceEqual(sources) && s.Targets.SequenceEqual(targets)))
					PendingScanStore.Remove(old.Id);
				var scan = new PendingScan {
					Kind = kind, Sources = sources, Targets = targets, Direction = direction.ToString(),
					ResultMissing = snap.Forward.Count + snap.Reverse.Count,
					ResultPresent = snap.Present.Count,
				};
				scan.ResultFile = scan.Id + ".json";
				PendingScanStore.SaveSnapshot(scan.ResultFile, snap);
				PendingScanStore.Upsert(scan);
				RefreshPendingScans();
			}
			catch { /* a Continuação é um extra: falhar aqui não pode atrapalhar o resultado na tela */ }
		}

		void RestoreMissingResult(PendingScan scan) {
			var snap = PendingScanStore.LoadSnapshot(scan.ResultFile);
			if (snap == null) {
				_ = MessageBoxService.Show(App.Lang["Continue.ResultGone"]);
				return;
			}
			var dir = Enum.TryParse<MissingDirection>(scan.Direction, out var d) ? d : MissingDirection.AtoB;
			ScanKindAudio = scan.IsAudio;
			MissingSourceFolders.Clear();
			foreach (var f in scan.Sources) MissingSourceFolders.Add(f);
			MissingTargetFolders.Clear();
			foreach (var f in scan.Targets) MissingTargetFolders.Add(f);
			SetMissingDirection(dir);
			MissingItems.Clear(); MissingReverseItems.Clear(); PresentItems.Clear(); UnanalyzedItems.Clear();
			var summary = new List<string>();
			bool Keep(VDF.Core.MissingFile m) => File.Exists(m.Path) && !ignoredMissing.Contains(m.Path);
			if (dir is MissingDirection.AtoB or MissingDirection.Both) {
				foreach (var m in snap.Forward.Where(Keep)) {
					var row = new MissingRowVM(m, scan.Targets[0], isReverse: false);
					row.Copied = File.Exists(Path.Combine(scan.Targets[0], m.RelativePath));
					MissingItems.Add(row);
				}
				foreach (var p in snap.Present) PresentItems.Add(new PresentRowVM(p));
				summary.Add(string.Format(System.Globalization.CultureInfo.CurrentCulture, App.Lang["Missing.SummaryForward"],
					snap.ForwardTotal, snap.ForwardPresent, MissingItems.Count, snap.ForwardUnanalyzed));
				MissingForwardCopyInfo = string.Format(System.Globalization.CultureInfo.CurrentCulture, App.Lang["Missing.CopyDest"], scan.Targets[0]);
			}
			if (dir is MissingDirection.BtoA or MissingDirection.Both) {
				foreach (var m in snap.Reverse.Where(Keep)) {
					var row = new MissingRowVM(m, scan.Sources[0], isReverse: true);
					row.Copied = File.Exists(Path.Combine(scan.Sources[0], m.RelativePath));
					MissingReverseItems.Add(row);
				}
				summary.Add(string.Format(System.Globalization.CultureInfo.CurrentCulture, App.Lang["Missing.SummaryReverse"],
					snap.ReverseTotal, snap.ReversePresent, MissingReverseItems.Count, snap.ReverseUnanalyzed));
				MissingReverseCopyInfo = string.Format(System.Globalization.CultureInfo.CurrentCulture, App.Lang["Missing.CopyDest"], scan.Sources[0]);
			}
			ShowMissingForward = dir is MissingDirection.AtoB or MissingDirection.Both;
			ShowMissingReverse = dir is MissingDirection.BtoA or MissingDirection.Both;
			MissingSummary = string.Join("\n", summary);
			foreach (var u in snap.Unanalyzed) UnanalyzedItems.Add(new UnanalyzedRowVM(u));
			ShowUnanalyzedList = false;
			HasMissingReport = true;
			RaiseMissingEmptyChanged();
			ActiveShellView = ShellView.Missing;
			this.RaisePropertyChanged(nameof(ModeTitle));
		}

		public ReactiveCommand<PendingScanRowVM, Unit> ContinuePendingCommand => ReactiveCommand.CreateFromTask<PendingScanRowVM>(async row => {
			if (IsBusy || IsScanning) return;
			var scan = row.Scan;
			if (scan.IsResult) { RestoreMissingResult(scan); return; }
			var gone = scan.AllFolders().Where(p => !Directory.Exists(p)).ToList();
			if (gone.Count > 0) {
				await MessageBoxService.Show(App.Lang["Continue.FolderGone"] + Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, gone));
				return;
			}
			resumePendingId = scan.Id;
			ScanKindAudio = scan.IsAudio;
			if (scan.IsMissing) {
				MissingSourceFolders.Clear();
				foreach (var f in scan.Sources) MissingSourceFolders.Add(f);
				MissingTargetFolders.Clear();
				foreach (var f in scan.Targets) MissingTargetFolders.Add(f);
				if (Enum.TryParse<MissingDirection>(scan.Direction, out var dir)) SetMissingDirection(dir);
				ActiveShellView = ShellView.Missing;
				this.RaisePropertyChanged(nameof(ModeTitle));
				CompareMissingFoldersCommand.Execute().Subscribe();
			}
			else {
				SettingsFile.Instance.Includes.Clear();
				foreach (var f in scan.Folders) SettingsFile.Instance.Includes.Add(f);
				ActiveShellView = ShellView.Main;
				this.RaisePropertyChanged(nameof(ModeTitle));
				StartScanCommand.Execute("FullScan").Subscribe();
			}
		});

		public ReactiveCommand<PendingScanRowVM, Unit> DiscardPendingCommand => ReactiveCommand.Create<PendingScanRowVM>(row => {
			PendingScanStore.Remove(row.Scan.Id);
			RefreshPendingScans();
			if (!HasPendingScans && ActiveShellView == ShellView.Continue)
				ActiveShellView = ShellView.Home;
		});
	}

	/// <summary>Uma linha da lista "Continuação".</summary>
	public sealed class PendingScanRowVM {
		public PendingScan Scan { get; }
		public PendingScanRowVM(PendingScan scan) => Scan = scan;

		public string Title {
			get {
				string mode = App.Lang[Scan.IsMissing ? "Home.CardMiss" : "Home.CardDup"];
				string kind = App.Lang[Scan.IsAudio ? "Home.KindAudio" : "Home.KindVideo"];
				string folders = Scan.IsMissing
					? string.Join(", ", Scan.Sources) + " → " + string.Join(", ", Scan.Targets)
					: string.Join(", ", Scan.Folders);
				return $"{mode} · {kind} — {folders}";
			}
		}

		public bool IsResult => Scan.IsResult;
		public bool IsPaused => !Scan.IsResult;
		public string ResumeText => App.Lang[Scan.IsResult ? "Continue.OpenResult" : "Continue.Resume"];

		public string Detail {
			get {
				if (Scan.IsResult) {
					var span = DateTime.UtcNow - Scan.UpdatedUtc;
					string agoText = span.TotalMinutes < 2 ? App.Lang["Continue.JustNow"]
						: span.TotalHours < 1 ? string.Format(App.Lang["Continue.MinutesAgo"], (int)span.TotalMinutes)
						: span.TotalDays < 1 ? string.Format(App.Lang["Continue.HoursAgo"], (int)span.TotalHours)
						: string.Format(App.Lang["Continue.DaysAgo"], (int)span.TotalDays);
					return string.Format(App.Lang["Continue.ResultDetail"], Scan.ResultMissing, Scan.ResultPresent) + " · " + agoText;
				}
				string progress = Scan.Total > 0
					? string.Format(App.Lang["Continue.Progress"], Scan.Done.ToString("N0"), Scan.Total.ToString("N0"))
					: App.Lang["Continue.NoProgress"];
				var ago = DateTime.UtcNow - Scan.UpdatedUtc;
				string when = ago.TotalMinutes < 2 ? App.Lang["Continue.JustNow"]
					: ago.TotalHours < 1 ? string.Format(App.Lang["Continue.MinutesAgo"], (int)ago.TotalMinutes)
					: ago.TotalDays < 1 ? string.Format(App.Lang["Continue.HoursAgo"], (int)ago.TotalHours)
					: string.Format(App.Lang["Continue.DaysAgo"], (int)ago.TotalDays);
				return progress + " · " + when;
			}
		}

		public double Percent => Scan.Total > 0 ? Math.Min(100, Scan.Done * 100.0 / Scan.Total) : 0;
	}
}
