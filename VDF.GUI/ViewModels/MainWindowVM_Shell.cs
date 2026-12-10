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

using System.Reactive;
using ReactiveUI;
using VDF.GUI.Data;

namespace VDF.GUI.ViewModels {
	// One-window shell (redesign stage 6): the tab strip is replaced by titlebar nav
	// links; Settings and Log are secondary views layered over the scanner.
	public partial class MainWindowVM {

		ShellView _ActiveShellView = ShellView.Home;
		public ShellView ActiveShellView {
			get => _ActiveShellView;
			set {
				if (value == _ActiveShellView) return;
				this.RaiseAndSetIfChanged(ref _ActiveShellView, value);
				this.RaisePropertyChanged(nameof(IsShellMainVisible));
				this.RaisePropertyChanged(nameof(IsShellSettingsVisible));
				this.RaisePropertyChanged(nameof(IsShellLogVisible));
				this.RaisePropertyChanged(nameof(IsShellMissingVisible));
				this.RaisePropertyChanged(nameof(IsShellHomeVisible));
				this.RaisePropertyChanged(nameof(IsShellContinueVisible));
				this.RaisePropertyChanged(nameof(ShowNavContinue));
				RaiseShellNavChanged();
			}
		}

		public bool IsShellMainVisible => ActiveShellView == ShellView.Main;
		public bool IsShellSettingsVisible => ActiveShellView == ShellView.Settings;
		public bool IsShellLogVisible => ActiveShellView == ShellView.Log;
		public bool IsShellMissingVisible => ActiveShellView == ShellView.Missing;
		public bool ShowNavMissing => ActiveShellView != ShellView.Missing;
		public bool IsShellHomeVisible => ActiveShellView == ShellView.Home;
		public bool ShowNavHome => ActiveShellView != ShellView.Home;
		/// <summary>Enquanto há varredura rodando fora da tela de progresso, oferece voltar a ela.</summary>
		public bool ShowNavProgress => IsScanning && ActiveShellView != ShellView.Main;

		ShellNavLinks NavLinks => ShellNav.For(ActiveShellView, IsReviewState);
		public bool ShowNavNewScan => NavLinks.NewScan;
		public bool ShowNavBackToResults => NavLinks.BackToResults;
		public bool ShowNavLog => NavLinks.Log;
		public bool ShowNavSettings => NavLinks.Settings;

		void RaiseShellNavChanged() {
			this.RaisePropertyChanged(nameof(ShowNavNewScan));
			this.RaisePropertyChanged(nameof(ShowNavBackToResults));
			this.RaisePropertyChanged(nameof(ShowNavLog));
			this.RaisePropertyChanged(nameof(ShowNavSettings));
			this.RaisePropertyChanged(nameof(ShowNavMissing));
			this.RaisePropertyChanged(nameof(ShowNavHome));
			this.RaisePropertyChanged(nameof(ShowNavContinue));
			this.RaisePropertyChanged(nameof(ShowNavProgress));
		}

		/// <summary>Menu inicial: escolhe o que fazer (Duplicados/Faltantes x Vídeos/Áudios) e abre a tela certa.</summary>
		public ReactiveCommand<string, Unit> OpenModeCommand => ReactiveCommand.Create<string>(mode => {
			ScanKindAudio = mode.EndsWith("Audio");
			// Com uma varredura em andamento, qualquer modo leva de volta ao progresso dela.
			ActiveShellView = IsScanning ? ShellView.Main : mode.StartsWith("Miss") ? ShellView.Missing : ShellView.Main;
			this.RaisePropertyChanged(nameof(ModeTitle));
		});

		/// <summary>Título da tela atual conforme o modo escolhido no menu inicial.</summary>
		public string ModeTitle => ActiveShellView == ShellView.Missing
			? (ScanKindAudio ? App.Lang["Home.MissAudio"] : App.Lang["Home.MissVideo"])
			: (ScanKindAudio ? App.Lang["Home.DupAudio"] : App.Lang["Home.DupVideo"]);

		public ReactiveCommand<string, Unit> ShowShellViewCommand => ReactiveCommand.Create<string>(view => {
			ActiveShellView = Enum.Parse<ShellView>(view);
		});
	}
}
