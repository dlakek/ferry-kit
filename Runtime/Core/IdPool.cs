using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FerryKit.Core
{
    public interface IIdPool<T>
    {
        /// <summary>Allocates the next available ID.</summary>
        T NextId();

        /// <summary>Returns an allocated ID to the pool. Pools that do not track live IDs ignore it.</summary>
        void ReleaseId(T id);
    }

    /// <summary>
    /// Allocates IDs in a circular fashion within an inclusive range.
    /// After returning the maximum ID, the next allocation returns the starting ID.
    /// Use this only when wrapping cannot collide with IDs that are still in use.
    /// </summary>
    public class CircularIdPool<T, TOp> : IIdPool<T>
        where T : struct
        where TOp : struct, INumOp<T>
    {
        private readonly TOp _op = default;
        private readonly T _startId;
        private readonly T _maxId;

        private T _curId;

        public CircularIdPool() : this(default(TOp).Zero, default(TOp).Max) { }
        public CircularIdPool(T startId) : this(startId, default(TOp).Max) { }
        public CircularIdPool(T startId, T maxId)
        {
            IdPoolGuard.ThrowIfInvalidRange<T, TOp>(startId, maxId);
            _startId = startId;
            _maxId = maxId;
            _curId = maxId;
        }

        [MethodImpl(Opt.Inline)]
        public T NextId() => _op.GTE(_curId, _maxId)
            ? _curId = _startId
            : _op.Inc(ref _curId);

        /// <summary>Does nothing because circular pools do not track live IDs.</summary>
        public void ReleaseId(T id) { }
    }

    /// <summary>
    /// Allocates IDs within an inclusive range and recycles IDs after <see cref="ReleaseId(T)"/>.
    /// Allocation fails while every ID in the range is in use.
    /// This is suitable when allocated IDs have long or unpredictable lifetimes.
    /// </summary>
    public class RecyclableIdPool<T, TOp> : IIdPool<T>
        where T : struct
        where TOp : struct, INumOp<T>
    {
        private readonly HashSet<T> _usingIds = new();
        private readonly Stack<T> _usableIds = new();
        private readonly TOp _op = default;
        private readonly T _maxId;

        private T _curId;
        private bool _hasAllocated;

        public RecyclableIdPool() : this(default(TOp).Zero, default(TOp).Max) { }
        public RecyclableIdPool(T startId) : this(startId, default(TOp).Max) { }
        public RecyclableIdPool(T startId, T maxId)
        {
            IdPoolGuard.ThrowIfInvalidRange<T, TOp>(startId, maxId);
            _maxId = maxId;
            _curId = startId;
        }

        [MethodImpl(Opt.Inline)]
        public T NextId()
        {
            if (!_usableIds.TryPop(out T id))
            {
                // The first allocation returns startId itself; later ones advance the cursor.
                if (!_hasAllocated)
                {
                    id = _curId;
                    _hasAllocated = true;
                }
                else
                {
                    if (_op.GTE(_curId, _maxId))
                        ThrowExhausted(_maxId);

                    id = _op.Inc(ref _curId);
                }
            }
            _usingIds.Add(id);
            return id;
        }

        [MethodImpl(Opt.Inline)]
        public void ReleaseId(T id)
        {
            if (!_usingIds.Remove(id))
                ThrowInvalidRelease(id);

            _usableIds.Push(id);
        }

        [MethodImpl(Opt.NoInline)]
        private static void ThrowExhausted(T maxId) => throw new InvalidOperationException($"no more IDs available. max: {maxId}");

        [MethodImpl(Opt.NoInline)]
        private static void ThrowInvalidRelease(T id) => throw new InvalidOperationException($"ID {id} is not currently in use or already released.");
    }

    /// <summary>
    /// Tracks a fixed, contiguous ID range with one usage bit per ID, packed into 64-bit words.
    /// This avoids per-entry hash and stack storage and is most suitable for bounded ranges where
    /// allocating one bit for every possible ID is acceptable.
    /// </summary>
    public class BitArrayIdPool<T, TOp> : IIdPool<T>
        where T : struct
        where TOp : struct, INumOp<T>
    {
        private const int _defaultCapacity = 1024;
        private const int _wordShift = 6;
        private const int _wordMask = (1 << _wordShift) - 1;

        private readonly TOp _op = default;
        private readonly T _startId;
        private readonly int _capacity;
        private readonly ulong[] _usedWords;

        private int _curIdx;
        private int _availableCount;

        public BitArrayIdPool() : this(default(TOp).Zero, _defaultCapacity) { }
        public BitArrayIdPool(T startId) : this(startId, _defaultCapacity) { }
        public BitArrayIdPool(T startId, int capacity)
        {
            IdPoolGuard.ThrowIfNegative<T, TOp>(startId);
            if (capacity <= 0)
                throw new ArgumentException("capacity must be greater than 0.");

            if (_op.LT(_op.Sub(_op.Max, startId), _op.FromInt(capacity - 1)))
                throw new ArgumentException("capacity exceeds the available ID range from startId.");

            _startId = startId;
            _capacity = capacity;
            _usedWords = new ulong[(int)(((uint)capacity + _wordMask) >> _wordShift)]; // uint math keeps int.MaxValue in range.
            _availableCount = capacity;

            // Mark the padding bits after the last ID as used so the word scan never returns them.
            int paddingStart = capacity & _wordMask;
            if (paddingStart != 0)
            {
                _usedWords[^1] = ulong.MaxValue << paddingStart;
            }
        }

        public T NextId()
        {
            if (_availableCount == 0)
                return ThrowExhausted();

            int idx = FindFreeIndex(_curIdx);
            _usedWords[idx >> _wordShift] |= 1UL << idx;
            --_availableCount;
            _curIdx = idx + 1 < _capacity ? idx + 1 : 0;
            return _op.Add(_startId, _op.FromInt(idx));
        }

        [MethodImpl(Opt.Inline)]
        public void ReleaseId(T id)
        {
            if (_op.LT(id, _startId))
                ThrowOutOfBounds(id, _startId, _capacity);

            T offset = _op.Sub(id, _startId);
            if (_op.GTE(offset, _op.FromInt(_capacity)))
                ThrowOutOfBounds(id, _startId, _capacity);

            int idx = _op.ToInt(offset);
            ref ulong word = ref _usedWords[idx >> _wordShift];
            ulong bit = 1UL << idx;
            if ((word & bit) == 0)
                ThrowAlreadyReleased(id);

            word &= ~bit;
            ++_availableCount;
        }

        /// <summary>
        /// Returns the first free index at or after <paramref name="start"/>, wrapping to the beginning.
        /// The caller guarantees that a free index exists, so whole used words are skipped 64 IDs at a time.
        /// </summary>
        private int FindFreeIndex(int start)
        {
            var words = _usedWords;
            int wordIndex = start >> _wordShift;
            ulong free = ~words[wordIndex] & (ulong.MaxValue << start);
            while (free == 0)
            {
                if (++wordIndex == words.Length)
                    wordIndex = 0;

                // Revisiting the start word reads its full width, which covers the IDs before the cursor.
                free = ~words[wordIndex];
            }
            return (wordIndex << _wordShift) + TrailingZeroCount(free);
        }

        // Isolates the lowest set bit and maps it through a de Bruijn sequence; the wrapping arithmetic is intentional.
        [MethodImpl(Opt.Inline)]
        private static int TrailingZeroCount(ulong value)
            => DeBruijnPositions[unchecked((int)(((value & (0UL - value)) * 0x03F79D71B4CB0A89UL) >> 58))];

        private static ReadOnlySpan<byte> DeBruijnPositions => new byte[]
        {
            0, 1, 48, 2, 57, 49, 28, 3, 61, 58, 50, 42, 38, 29, 17, 4,
            62, 55, 59, 36, 53, 51, 43, 22, 45, 39, 33, 30, 24, 18, 12, 5,
            63, 47, 56, 27, 60, 41, 37, 16, 54, 35, 52, 21, 44, 32, 23, 11,
            46, 26, 40, 15, 34, 20, 31, 10, 25, 14, 19, 9, 13, 8, 7, 6,
        };

        [MethodImpl(Opt.NoInline)]
        private static T ThrowExhausted() => throw new InvalidOperationException("pool exhausted: no bits available.");

        [MethodImpl(Opt.NoInline)]
        private static void ThrowOutOfBounds(T id, T startId, int capacity)
            => throw new ArgumentOutOfRangeException(nameof(id), $"ID {id} is out of bounds. startId: {startId}, capacity: {capacity}");

        [MethodImpl(Opt.NoInline)]
        private static void ThrowAlreadyReleased(T id) => throw new InvalidOperationException($"ID {id} is already released.");
    }

    /// <summary>
    /// Validates constructor arguments shared by the ID pools.
    /// </summary>
    internal static class IdPoolGuard
    {
        internal static void ThrowIfNegative<T, TOp>(T startId) where TOp : struct, INumOp<T>
        {
            TOp op = default;
            if (op.LT(startId, op.Zero))
                throw new ArgumentException("startId must be non-negative.");
        }

        internal static void ThrowIfInvalidRange<T, TOp>(T startId, T maxId) where TOp : struct, INumOp<T>
        {
            ThrowIfNegative<T, TOp>(startId);
            if (default(TOp).LT(maxId, startId))
                throw new ArgumentException("maxId must be greater than or equal to startId.");
        }
    }
}
