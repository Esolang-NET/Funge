using System.Collections;

namespace Esolang.Funge.Processor.Tests;

public class IntDequeTests
{
    static string Join(IntDeque deque) => string.Join(",", deque);

    [Test]
    public async Task PushFront_PopFront_IsLifo()
    {
        var deque = new IntDeque();
        await Assert.That(deque.Count).IsEqualTo(0);

        deque.PushFront(1);
        deque.PushFront(2);
        deque.PushFront(3);

        await Assert.That(deque.Count).IsEqualTo(3);
        await Assert.That(deque.PeekFront()).IsEqualTo(3);
        await Assert.That(deque.PeekBack()).IsEqualTo(1);
        await Assert.That(Join(deque)).IsEqualTo("3,2,1");
        await Assert.That(deque.PopFront()).IsEqualTo(3);
        await Assert.That(deque.PopFront()).IsEqualTo(2);
        await Assert.That(deque.PopFront()).IsEqualTo(1);
        await Assert.That(deque.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PushBack_PopBack_AndMixedEnds()
    {
        var deque = new IntDeque();
        deque.PushBack(1);
        deque.PushBack(2);
        deque.PushFront(0);
        deque.PushBack(3);

        await Assert.That(Join(deque)).IsEqualTo("0,1,2,3");
        await Assert.That(deque.PopBack()).IsEqualTo(3);
        await Assert.That(deque.PopFront()).IsEqualTo(0);
        await Assert.That(deque.PeekFront()).IsEqualTo(1);
        await Assert.That(deque.PeekBack()).IsEqualTo(2);
        await Assert.That(deque.PopBack()).IsEqualTo(2);
        await Assert.That(deque.PopBack()).IsEqualTo(1);
        await Assert.That(deque.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Grow_WhileNotWrapped_PreservesOrder()
    {
        var deque = new IntDeque();
        for (var i = 0; i < 100; i++)
            deque.PushBack(i);

        await Assert.That(deque.Count).IsEqualTo(100);
        await Assert.That(string.Join(",", deque.ToArray()))
            .IsEqualTo(string.Join(",", Enumerable.Range(0, 100)));
    }

    [Test]
    public async Task Grow_WhileWrapped_PreservesOrder()
    {
        var deque = new IntDeque();
        // Fill the initial capacity of 4, then move the head forward and
        // refill so the live range wraps around the end of the buffer.
        deque.PushBack(1);
        deque.PushBack(2);
        deque.PushBack(3);
        deque.PushBack(4);
        await Assert.That(deque.PopFront()).IsEqualTo(1);
        await Assert.That(deque.PopFront()).IsEqualTo(2);
        deque.PushBack(5);
        deque.PushBack(6);
        await Assert.That(Join(deque)).IsEqualTo("3,4,5,6");

        // Full and wrapped: the next push at either end grows and unwraps.
        deque.PushBack(7);
        await Assert.That(Join(deque)).IsEqualTo("3,4,5,6,7");
        deque.PushFront(2);
        deque.PushFront(1);
        deque.PushFront(0);
        await Assert.That(Join(deque)).IsEqualTo("0,1,2,3,4,5,6,7");

        // Wrap again at the new capacity and grow from the front.
        await Assert.That(deque.PopBack()).IsEqualTo(7);
        await Assert.That(deque.PopBack()).IsEqualTo(6);
        deque.PushFront(-1);
        deque.PushFront(-2);
        await Assert.That(Join(deque)).IsEqualTo("-2,-1,0,1,2,3,4,5");
        deque.PushFront(-3);
        await Assert.That(Join(deque)).IsEqualTo("-3,-2,-1,0,1,2,3,4,5");
        await Assert.That(string.Join(",", deque.ToArray()))
            .IsEqualTo("-3,-2,-1,0,1,2,3,4,5");
    }

    [Test]
    public async Task Churn_BothEnds_MatchesListModel()
    {
        var deque = new IntDeque();
        var model = new List<int>(); // front = index 0
        var random = new Random(42);
        for (var step = 0; step < 5000; step++)
        {
            switch (random.Next(4))
            {
                case 0:
                    deque.PushFront(step);
                    model.Insert(0, step);
                    break;
                case 1:
                    deque.PushBack(step);
                    model.Add(step);
                    break;
                case 2 when model.Count > 0:
                    await Assert.That(deque.PopFront()).IsEqualTo(model[0]);
                    model.RemoveAt(0);
                    break;
                case 3 when model.Count > 0:
                    await Assert.That(deque.PopBack()).IsEqualTo(model[^1]);
                    model.RemoveAt(model.Count - 1);
                    break;
                default:
                    deque.PushFront(step);
                    model.Insert(0, step);
                    break;
            }
            await Assert.That(deque.Count).IsEqualTo(model.Count);
        }
        await Assert.That(Join(deque)).IsEqualTo(string.Join(",", model));
        await Assert.That(string.Join(",", deque.ToArray()))
            .IsEqualTo(string.Join(",", model));
    }

    [Test]
    public async Task Clear_EmptiesAndDequeStaysUsable()
    {
        var deque = new IntDeque([1, 2, 3]);
        deque.Clear();
        await Assert.That(deque.Count).IsEqualTo(0);
        await Assert.That(Join(deque)).IsEqualTo("");
        await Assert.That(deque.ToArray().Length).IsEqualTo(0);

        deque.Clear();
        deque.PushBack(9);
        deque.PushFront(8);
        await Assert.That(Join(deque)).IsEqualTo("8,9");
    }

    [Test]
    public async Task CopyConstructor_TakesTopFirstOrder()
    {
        var empty = new IntDeque([]);
        await Assert.That(empty.Count).IsEqualTo(0);

        var deque = new IntDeque(Enumerable.Range(0, 50));
        await Assert.That(deque.Count).IsEqualTo(50);
        await Assert.That(deque.PeekFront()).IsEqualTo(0);
        await Assert.That(deque.PeekBack()).IsEqualTo(49);

        var copy = new IntDeque(deque);
        await Assert.That(Join(copy)).IsEqualTo(Join(deque));
        copy.PopFront();
        await Assert.That(deque.Count).IsEqualTo(50);
    }

    [Test]
    public async Task Enumerator_ResetDisposeAndNonGeneric()
    {
        var deque = new IntDeque([10, 20, 30]);
        var enumerator = deque.GetEnumerator();
        await Assert.That(enumerator.MoveNext()).IsTrue();
        await Assert.That(enumerator.Current).IsEqualTo(10);
        enumerator.Reset();
        await Assert.That(enumerator.MoveNext()).IsTrue();
        await Assert.That(enumerator.Current).IsEqualTo(10);
        enumerator.Dispose();

        IEnumerable nonGeneric = deque;
        var seen = new List<int>();
        foreach (var value in nonGeneric)
            seen.Add((int)value!);
        await Assert.That(string.Join(",", seen)).IsEqualTo("10,20,30");

        using var generic = ((IEnumerable<int>)deque).GetEnumerator();
        await Assert.That(generic.MoveNext()).IsTrue();
        await Assert.That(((IEnumerator)generic).Current).IsEqualTo(10);
    }
}
