// Newtec Folder Check — seletor "Vídeos / Áudios" compartilhado pelas telas Duplicados e Faltantes.
using ReactiveUI;

namespace VDF.GUI.ViewModels {
	public partial class MainWindowVM {
		bool _ScanKindAudio;
		/// <summary>True = localizar áudios (músicas); false = vídeos e fotos.</summary>
		public bool ScanKindAudio {
			get => _ScanKindAudio;
			set {
				if (_ScanKindAudio == value) return;
				this.RaiseAndSetIfChanged(ref _ScanKindAudio, value);
				this.RaisePropertyChanged(nameof(ScanKindVideo));
				this.RaisePropertyChanged(nameof(ModeTitle));
			}
		}
		public bool ScanKindVideo {
			get => !_ScanKindAudio;
			set { if (value) ScanKindAudio = false; }
		}

		/// <summary>Tipo da última varredura concluída (decide se miniaturas fazem sentido).</summary>
		bool lastScanWasAudio;
	}
}
