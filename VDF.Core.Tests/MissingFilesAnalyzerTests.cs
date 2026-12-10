// Newtec Folder Check — testes da lógica "pasta A menos pasta B".
using VDF.Core.ViewModels;

namespace VDF.Core.Tests;

public class MissingFilesAnalyzerTests : IDisposable {
	readonly string root = Path.Combine(Path.GetTempPath(), "NFC-missing-" + Guid.NewGuid().ToString("N"));
	readonly string a, b;

	public MissingFilesAnalyzerTests() {
		a = Path.Combine(root, "A"); b = Path.Combine(root, "B");
		Directory.CreateDirectory(a); Directory.CreateDirectory(b);
	}
	public void Dispose() { try { Directory.Delete(root, true); } catch { } }

	string Make(string folder, string rel, string content = "x") {
		string p = Path.Combine(folder, rel);
		Directory.CreateDirectory(Path.GetDirectoryName(p)!);
		File.WriteAllText(p, content);
		return p;
	}

	[Fact]
	public void Validate_RejectsSameNestedAndMissingFolders() {
		Assert.NotNull(MissingFilesAnalyzer.Validate(a, a));
		Assert.NotNull(MissingFilesAnalyzer.Validate(root, a));
		Assert.NotNull(MissingFilesAnalyzer.Validate(a, Path.Combine(root, "naoexiste")));
		Assert.Null(MissingFilesAnalyzer.Validate(a, b));
	}

	[Fact]
	public void IsUnder_DoesNotConfuseSiblingFoldersWithSamePrefix() {
		Assert.True(MissingFilesAnalyzer.IsUnder(Path.Combine(a, "x.mp4"), a));
		Assert.False(MissingFilesAnalyzer.IsUnder(a + "2" + Path.DirectorySeparatorChar + "x.mp4", a));
	}

	[Fact]
	public void Analyze_SplitsMissingPresentAndUnanalyzed() {
		var present = new FileEntry(Make(a, "tem.mp4"));
		var missing = new FileEntry(Make(a, Path.Combine("sub", "falta.mp4")));
		var broken = new FileEntry(Make(a, "quebrado.mp4")) { Flags = EntryFlags.MetadataError };
		var inB = new FileEntry(Make(b, "tem_baixa_qualidade.mp4"));
		var gid = Guid.NewGuid();
		var dups = new[] {
			new DuplicateItem(present, 0, gid, DuplicateFlags.None) { Similarity = 97f },
			new DuplicateItem(inB, 0, gid, DuplicateFlags.None) { Similarity = 97f },
		};

		var report = MissingFilesAnalyzer.Analyze(a, b, dups, new[] { present, missing, broken, inB });

		Assert.Single(report.Present);
		Assert.Equal(inB.Path, report.Present[0].PathInB);
		Assert.Single(report.Missing);
		Assert.Equal(Path.Combine("sub", "falta.mp4"), report.Missing[0].RelativePath);
		Assert.Single(report.Unanalyzed);
		Assert.Equal(3, report.TotalInA); // o arquivo da B nunca conta como "da A"
	}

	[Fact]
	public void Analyze_GroupWithOnlyFilesFromA_StaysMissing() {
		var a1 = new FileEntry(Make(a, "dup1.mp4"));
		var a2 = new FileEntry(Make(a, "dup2.mp4"));
		var gid = Guid.NewGuid();
		var dups = new[] {
			new DuplicateItem(a1, 0, gid, DuplicateFlags.None),
			new DuplicateItem(a2, 0, gid, DuplicateFlags.None),
		};
		var report = MissingFilesAnalyzer.Analyze(a, b, dups, new[] { a1, a2 });
		Assert.Equal(2, report.Missing.Count);
		Assert.Empty(report.Present);
	}

	[Fact]
	public void CopyToFolderB_KeepsSubfolderAndNeverOverwrites() {
		string src = Make(a, Path.Combine("sub", "clipe.mp4"), "conteudo-A");
		var file = new MissingFile { Path = src, RelativePath = Path.Combine("sub", "clipe.mp4") };

		string first = MissingFilesAnalyzer.CopyToFolderB(file, b);
		Assert.Equal(Path.Combine(b, "sub", "clipe.mp4"), first);

		File.WriteAllText(first, "conteudo-ja-existente");
		string second = MissingFilesAnalyzer.CopyToFolderB(file, b);
		Assert.Equal(Path.Combine(b, "sub", "clipe (2).mp4"), second);
		Assert.Equal("conteudo-ja-existente", File.ReadAllText(first));
		Assert.Equal("conteudo-A", File.ReadAllText(second));
	}

	[Fact]
	public void Analyze_MultipleFolders_PresentInAnyTargetCountsAsPresent() {
		string a2 = Path.Combine(root, "A2"), b2 = Path.Combine(root, "B2");
		Directory.CreateDirectory(a2); Directory.CreateDirectory(b2);
		var inA2 = new FileEntry(Make(a2, "so_na_a2.mp4"));
		var inA = new FileEntry(Make(a, "tem_na_b2.mp4"));
		var inB2 = new FileEntry(Make(b2, "copia.mp4"));
		var gid = Guid.NewGuid();
		var dups = new[] {
			new DuplicateItem(inA, 0, gid, DuplicateFlags.None) { Similarity = 98f },
			new DuplicateItem(inB2, 0, gid, DuplicateFlags.None) { Similarity = 98f },
		};
		var report = MissingFilesAnalyzer.Analyze(new[] { a, a2 }, new[] { b, b2 }, dups, new[] { inA2, inA, inB2 });
		Assert.Single(report.Present);
		Assert.Single(report.Missing);
		Assert.Equal(a2, report.Missing[0].SourceRoot);
	}

	[Fact]
	public void Analyze_ReverseDirection_ListsWhatExistsOnlyInB() {
		var inA = new FileEntry(Make(a, "comum_a.mp4"));
		var inB = new FileEntry(Make(b, "comum_b.mp4"));
		var onlyB = new FileEntry(Make(b, "so_na_b.mp4"));
		var gid = Guid.NewGuid();
		var dups = new[] {
			new DuplicateItem(inA, 0, gid, DuplicateFlags.None),
			new DuplicateItem(inB, 0, gid, DuplicateFlags.None),
		};
		var all = new[] { inA, inB, onlyB };
		var forward = MissingFilesAnalyzer.Analyze(new[] { a }, new[] { b }, dups, all);
		var reverse = MissingFilesAnalyzer.Analyze(new[] { b }, new[] { a }, dups, all);
		Assert.Empty(forward.Missing);
		Assert.Single(reverse.Missing);
		Assert.Equal("so_na_b.mp4", reverse.Missing[0].FileName);
	}

	[Fact]
	public void Validate_MultipleFolders_RejectsOverlapBetweenSourceAndTarget() {
		Assert.NotNull(MissingFilesAnalyzer.Validate(new[] { a, b }, new[] { b }));
		Assert.NotNull(MissingFilesAnalyzer.Validate(Array.Empty<string>(), new[] { b }));
		Assert.Null(MissingFilesAnalyzer.Validate(new[] { a }, new[] { b }));
	}

	[Fact]
	public void IgnoredStore_PersistsAcrossInstances() {
		string f = Path.Combine(root, "ign.json");
		var s1 = new IgnoredMissingStore(f);
		s1.Add(Path.Combine(a, "x.mp4"));
		var s2 = new IgnoredMissingStore(f);
		Assert.True(s2.Contains(Path.Combine(a, "x.mp4")));
		s2.Clear();
		Assert.False(new IgnoredMissingStore(f).Contains(Path.Combine(a, "x.mp4")));
	}
}
