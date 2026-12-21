using System.Collections;

namespace Esolang.Funge.Processor;

/// <summary>
/// Array-backed double-ended queue holding the cells of one stack.
/// The front of the deque is the top of the stack and the back is the
/// bottom, so enumeration runs top-first (the order the previous
/// <see cref="LinkedList{T}"/> representation enumerated in).
/// </summary>
/// <remarks>
/// Cells live in a power-of-two ring buffer that doubles when full, so
/// pushing and popping at either end (normal mode at the front,
/// invert/queue mode at the back) allocate nothing once the capacity
/// has been reached, instead of allocating a linked-list node per cell.
/// </remarks>
sealed class IntDeque : IEnumerable<int>
{
    int[] _items = [];
    // Index of the front (top) element; only meaningful while _count > 0.
    int _head;
    int _count;

    /// <summary>Initializes an empty deque.</summary>
    public IntDeque()
    {
    }

    /// <summary>
    /// Initializes a deque holding <paramref name="topFirst"/>, whose first
    /// element becomes the front (top) of the deque.
    /// </summary>
    public IntDeque(IEnumerable<int> topFirst)
    {
        foreach (var value in topFirst)
            PushBack(value);
    }

    /// <summary>Gets the number of cells in the deque.</summary>
    public int Count => _count;

    /// <summary>Pushes a value onto the front (top) of the deque.</summary>
    public void PushFront(int value)
    {
        if (_count == _items.Length)
            Grow();
        _head = (_head - 1) & (_items.Length - 1);
        _items[_head] = value;
        _count++;
    }

    /// <summary>Pushes a value onto the back (bottom) of the deque.</summary>
    public void PushBack(int value)
    {
        if (_count == _items.Length)
            Grow();
        _items[(_head + _count) & (_items.Length - 1)] = value;
        _count++;
    }

    /// <summary>
    /// Pops the front (top) value. The caller must ensure the deque is not empty.
    /// </summary>
    public int PopFront()
    {
        var value = _items[_head];
        _head = (_head + 1) & (_items.Length - 1);
        _count--;
        return value;
    }

    /// <summary>
    /// Pops the back (bottom) value. The caller must ensure the deque is not empty.
    /// </summary>
    public int PopBack()
    {
        _count--;
        return _items[(_head + _count) & (_items.Length - 1)];
    }

    /// <summary>
    /// Gets the front (top) value without removing it.
    /// The caller must ensure the deque is not empty.
    /// </summary>
    public int PeekFront() => _items[_head];

    /// <summary>
    /// Gets the back (bottom) value without removing it.
    /// The caller must ensure the deque is not empty.
    /// </summary>
    public int PeekBack() => _items[(_head + _count - 1) & (_items.Length - 1)];

    /// <summary>Removes all cells, keeping the allocated capacity.</summary>
    public void Clear()
    {
        _head = 0;
        _count = 0;
    }

    /// <summary>Copies the cells into a new array, top element first.</summary>
    public int[] ToArray()
    {
        var result = new int[_count];
        CopyTo(result);
        return result;
    }

    void Grow()
    {
        var grown = new int[_items.Length == 0 ? 4 : _items.Length * 2];
        CopyTo(grown);
        _items = grown;
        _head = 0;
    }

    // Copies the cells top-first into the start of destination, unwrapping
    // the ring buffer's two physical segments.
    void CopyTo(int[] destination)
    {
        var firstLength = Math.Min(_count, _items.Length - _head);
        Array.Copy(_items, _head, destination, 0, firstLength);
        Array.Copy(_items, 0, destination, firstLength, _count - firstLength);
    }

    /// <summary>Enumerates the cells top-first.</summary>
    public Enumerator GetEnumerator() => new(this);

    IEnumerator<int> IEnumerable<int>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the cells of an <see cref="IntDeque"/> top-first.</summary>
    public struct Enumerator : IEnumerator<int>
    {
        readonly IntDeque _deque;
        int _index;

        internal Enumerator(IntDeque deque)
        {
            _deque = deque;
            _index = -1;
        }

        /// <inheritdoc/>
        public readonly int Current
            => _deque._items[(_deque._head + _index) & (_deque._items.Length - 1)];

        readonly object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext() => ++_index < _deque._count;

        /// <inheritdoc/>
        public void Reset() => _index = -1;

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
