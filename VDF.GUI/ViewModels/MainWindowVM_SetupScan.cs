// /*
//     Copyright (C) 2026 0x90d
//     This file is part of VideoDuplicateFinder
//     VideoDuplicateFinder is free software: you can redistribute it and/or modify
//     it under the terms of the GNU Affero General Public License as published by
//     the Free Software Foundation, either version 3 of the License, or
//     (at your option) any later version.
//     VideoDuplicateFinder is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU Affero General Public License for more details.
//     You should have received a copy of the GNU Affero General Public License
//     along with VideoDuplicateFinder.  If not, see <http://www.gnu.org/licenses/>.
// */
//

using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using Avalonia.Threading;
using ReactiveUI;
using VDF.Core;
using VDF.Core.Utils;
using VDF.GUI.Data;
using VDF.GUI.Utils;
using VDF.GUI.Views;

namespace VDF.GUI.ViewModels {

	/// <summary>One folder row on the Setup screen (included or excluded).</summary>
	public sealed class SetupFolderVM : ReactiveObject {
		public SetupFolderVM(string path, bool isExcluded) {
			Path = path;
			IsExcluded = isExcluded;
			string? root = null;
			try { root = System.IO.Path.GetPathRoot(path); } catch (Exception) { }
			bool unc = path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal);
			DriveLabel = unc ?"＼＼" : string.IsNullOrEmpty(root) ? "＊" : root.TrimEnd('\\', '/');
		}

		public string Path { get; }
		public bool IsExcluded { get; }
		/// <summary>Drive chip: "D:", "＼＼" for UNC, "＊" for patterns.</summary>
		public string DriveLabel { get; }
	}

	// Setup + Scanning window states (redesign stage 2). Review state is the results view.
	public partial class MainWindowVM : ReactiveObject {

		// ---------- state switching ----------
		public bool IsSetupState => !IsScanning && Duplicates.Count == 0;
		public bool IsScanningState => IsScanning;
		public bool IsReviewState => !IsScanning && Duplicates.Count > 0;

		void RaiseScannerStateChanged() {
			this.RaisePropertyChanged(nameof(IsSetupState));
			this.RaisePropertyChanged(nameof(IsScanningState));
			this.RaisePropertyChanged(nameof(IsReviewState));
			RaiseShellNavChanged(); // "New scan" nav link follows the Review state
		}

		/// <summary>
		/// Titlebar "New scan": discards the current results and returns to the Setup
		/// screen so folders/profile can be changed first — it does NOT start the scan
		/// (the Setup screen's own Scan button does). Quick re-runs with unchanged
		/// settings live in the ⋯ menu (Rescan). The saved-results backup file on disk
		/// is left untouched.
		/// </summary>
		public ReactiveCommand<Unit, Unit> NewScanCommand => ReactiveCommand.CreateFromTask(async () => {
			if (Duplicates.Count > 0 &&
				await MessageBoxService.Show(App.Lang["Message.NewScanDiscardPrompt"],
					MessageBoxButtons.Yes | MessageBoxButtons.No) != MessageBoxButtons.Yes)
				return;
			DiscardResultsToSetup();
		});

		internal void DiscardResultsToSetup() {
			Duplicates.Clear(); // Reset event → checked counters/undo stack clear + state raise
			BuildActiveResultsView();
			RefreshGroupStats();
			// The fingerprint database may have grown since these results were produced.
			RebuildSetupFolders();
		}

		// ---------- folder list ----------
		public ObservableCollection<SetupFolderVM> SetupFolders { get; } = new();
		string _DatabaseInfoText = string.Empty;
		public string DatabaseInfoText {
			get => _DatabaseInfoText;
			set => this.RaiseAndSetIfChanged(ref _DatabaseInfoText, value);
		}

		internal void RebuildSetupFolders() {
			SetupFolders.Clear();
			foreach (var path in SettingsFile.Instance.Includes)
				SetupFolders.Add(new SetupFolderVM(path, isExcluded: false));
			foreach (var path in SettingsFile.Instance.Blacklists)
				SetupFolders.Add(new SetupFolderVM(path, isExcluded: true));

			RefreshDatabaseInfo();
		}

		void RefreshDatabaseInfo() {
			Task.Run(() => ScanEngine.DatabaseEntryCount).ContinueWith(t =>
				Dispatcher.UIThread.Post(() => {
					if (t.IsCompletedSuccessfully)
						DatabaseInfoText = string.Format(App.Lang["Setup.DatabaseInfo"], t.Result.ToString("N0"));
				}));
		}

		public ReactiveCommand<SetupFolderVM, Unit> RemoveSetupFolderCommand => ReactiveCommand.Create<SetupFolderVM>(folder => {
			if (folder == null) return;
			if (folder.IsExcluded)
				SettingsFile.Instance.Blacklists.Remove(folder.Path);
			else
				SettingsFile.Instance.Includes.Remove(folder.Path);
		});

		// ---------- scanning state ----------
		string _ScanStageText = string.Empty;
		/// <summary>Localizable-free stage chip text, e.g. "Scanning files 27/819".</summary>
		public string ScanStageText {
			get => _ScanStageText;
			set => this.RaiseAndSetIfChanged(ref _ScanStageText, value);
		}
		string _ScanCurrentFile = string.Empty;
		public string ScanCurrentFile {
			get => _ScanCurrentFile;
			set => this.RaiseAndSetIfChanged(ref _ScanCurrentFile, value);
		}

		/// <summary>Last few log lines, shown under the scan card.</summary>
		public ObservableCollection<LogTailRow> LogTail { get; } = new();
		internal const int LogTailLength = 4;
		internal void AppendLogTail(LogTailRow row) {
			LogTail.Add(row);
			while (LogTail.Count > LogTailLength)
				LogTail.RemoveAt(0);
		}
	}
}
