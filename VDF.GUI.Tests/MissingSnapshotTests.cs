using VDF.Core;
using VDF.GUI.Data;
using Xunit;

namespace VDF.GUI.Tests {
	public class MissingSnapshotTests {
		[Fact]
		public void Snapshot_RoundTripsThroughJson() {
			var snap = new MissingSnapshot { ForwardTotal = 5, ForwardPresent = 2 };
			snap.Forward.Add(new MissingFile { Path = @"F:\a\x.mkv", RelativePath = "x.mkv", Size = 123, Duration = TimeSpan.FromSeconds(61), PossibleMatchInB = @"Y:\b\x.mp4", PossibleMatchInBSeconds = 62 });
			snap.Present.Add(new PresentFile { PathInA = "a", PathInB = "b", Similarity = 91.5f });
			snap.Unanalyzed.Add(new UnanalyzedFile { Path = "u", Reason = "r" });
			string name = Guid.NewGuid().ToString("N") + ".json";
			try {
				PendingScanStore.SaveSnapshot(name, snap);
				var back = PendingScanStore.LoadSnapshot(name);
				Assert.NotNull(back);
				Assert.Equal(5, back!.ForwardTotal);
				Assert.Equal("x.mkv", back.Forward[0].RelativePath);
				Assert.Equal(TimeSpan.FromSeconds(61), back.Forward[0].Duration);
				Assert.Equal(@"Y:\b\x.mp4", back.Forward[0].PossibleMatchInB);
				Assert.Equal(91.5f, back.Present[0].Similarity);
				Assert.Equal("r", back.Unanalyzed[0].Reason);
			}
			finally { try { File.Delete(System.IO.Path.Combine(PendingScanStore.ResultsFolder, name)); } catch { } }
		}
	}
}
