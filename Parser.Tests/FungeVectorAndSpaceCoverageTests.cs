namespace Esolang.Funge.Parser.Tests;

public class FungeVectorCoverageTests
{
    [Test]
    public async Task Subtraction()
        => await Assert.That(new FungeVector(3, 5, 7) - new FungeVector(2, 3, 4)).IsEqualTo(new FungeVector(1, 2, 3));

    [Test]
    public async Task Negation()
        => await Assert.That(-new FungeVector(1, -2, 3)).IsEqualTo(new FungeVector(-1, 2, -3));

    [Test]
    public async Task ScalarMultiplication()
        => await Assert.That(new FungeVector(1, -2, 3) * 3).IsEqualTo(new FungeVector(3, -6, 9));

    [Test]
    public async Task EqualityOperatorsAndObjectEquals()
    {
        var vector = new FungeVector(1, 2, 3);
        await Assert.That(vector == new FungeVector(1, 2, 3)).IsTrue();
        await Assert.That(vector != new FungeVector(1, 2, 4)).IsTrue();
        await Assert.That(vector.Equals((object)new FungeVector(1, 2, 3))).IsTrue();
        await Assert.That(vector.Equals((object)new FungeVector(3, 2, 1))).IsFalse();
        await Assert.That(vector.Equals(null)).IsFalse();
        await Assert.That(vector.Equals("(1, 2, 3)")).IsFalse();
    }

    [Test]
    public async Task ToString_FormatsComponents()
        => await Assert.That(new FungeVector(1, -2, 3).ToString()).IsEqualTo("(1, -2, 3)");
}

public class FungeSpaceCoverageTests
{
    [Test]
    public async Task SetCellToSpace_RemovesStoredCell()
    {
        var space = new FungeSpace();
        var pos = new FungeVector(2, 3, 4);
        space[pos] = 'X';
        await Assert.That(space.CellCount).IsEqualTo(1);

        space[pos] = ' ';

        await Assert.That(space[pos]).IsEqualTo(' ');
        await Assert.That(space.CellCount).IsEqualTo(0);
    }

    [Test]
    public async Task SnapshotCells_ReturnsStoredCellsOnly_AsCopy()
    {
        var space = FungeParser.Parse("A B\nC");
        var snapshot = space.SnapshotCells();

        await Assert.That(snapshot.Count).IsEqualTo(3);
        await Assert.That(snapshot[new FungeVector(0, 0)]).IsEqualTo('A');
        await Assert.That(snapshot[new FungeVector(2, 0)]).IsEqualTo('B');
        await Assert.That(snapshot[new FungeVector(0, 1)]).IsEqualTo('C');
        // The space cell at (1, 0) is not stored.
        await Assert.That(snapshot.ContainsKey(new FungeVector(1, 0))).IsFalse();

        // The snapshot is a copy: later changes do not leak into it.
        space[new FungeVector(0, 0)] = 'Z';
        space[new FungeVector(2, 0)] = ' ';
        space[new FungeVector(5, 5, 5)] = 'Q';
        await Assert.That(snapshot.Count).IsEqualTo(3);
        await Assert.That(snapshot[new FungeVector(0, 0)]).IsEqualTo('A');
        await Assert.That(snapshot[new FungeVector(2, 0)]).IsEqualTo('B');
        await Assert.That(snapshot.ContainsKey(new FungeVector(5, 5, 5))).IsFalse();
    }

    [Test]
    public async Task SnapshotCells_EmptySpace_ReturnsEmpty()
    {
        var snapshot = new FungeSpace().SnapshotCells();
        await Assert.That(snapshot.Count).IsEqualTo(0);
    }

    [Test]
    public async Task HasBounds_ReflectsStoredCellsAndEnsureBounds()
    {
        var space = new FungeSpace();
        await Assert.That(space.HasBounds).IsFalse();
        space.EnsureBounds(new FungeVector(1, 2, 3));
        await Assert.That(space.HasBounds).IsTrue();

        var parsed = FungeParser.Parse("@");
        await Assert.That(parsed.HasBounds).IsTrue();
    }

    [Test]
    public async Task Advance_EmptySpace_ReturnsPositionUnchanged()
    {
        var space = new FungeSpace();
        var pos = new FungeVector(5, -7, 9);
        await Assert.That(space.Advance(pos, FungeVector.East)).IsEqualTo(pos);
    }

    [Test]
    public async Task Advance_WrapsNorthBeyondMinY()
    {
        var space = FungeParser.Parse("A\nB\nC");
        var next = space.Advance(new FungeVector(0, 0), FungeVector.North);
        await Assert.That(next).IsEqualTo(new FungeVector(0, 2));
    }

    [Test]
    public async Task Advance_WrapsHighBeyondMinZ()
    {
        var space = FungeParser.Parse("A\fB");
        var next = space.Advance(new FungeVector(0, 0, 0), FungeVector.High);
        await Assert.That(next).IsEqualTo(new FungeVector(0, 0, 1));
    }

    [Test]
    public async Task ParseFile_ReadsProgramFromDisk(CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.b98");
        try
        {
            await File.WriteAllTextAsync(path, "AB\nCD", cancellationToken);
            var space = FungeParser.ParseFile(path, cancellationToken);
            await Assert.That(space[new FungeVector(1, 1)]).IsEqualTo('D');
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
