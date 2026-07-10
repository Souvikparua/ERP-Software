using System.Security.Cryptography;

namespace SmartERP.Common.Guids;

/// <summary>
/// Generates <see cref="Guid"/> values that sort in ascending order <em>as SQL Server sorts them</em>,
/// so they behave like an identity column when inserted into a clustered index.
/// </summary>
/// <remarks>
/// <para><b>Why this exists.</b> <see cref="Guid.NewGuid"/> is random. Random keys land in the middle of
/// a clustered index, splitting pages on nearly every insert. On a table taking a few thousand rows a
/// day - stock ledger entries, invoice lines - the index is 70%+ fragmented within months, and every
/// range scan pays for it.</para>
///
/// <para><b>The trick.</b> SQL Server does not compare <c>uniqueidentifier</c> left to right. It compares
/// storage bytes in the order <c>10,11,12,13,14,15</c> first, then <c>8,9</c>, then <c>6,7</c>, then
/// <c>4,5</c>, then <c>0,1,2,3</c>. Put an ascending timestamp in bytes 10-15 and the values ascend
/// from SQL Server's point of view, whatever they look like when printed.</para>
///
/// <para><b>Layout</b> (indices into <see cref="Guid.ToByteArray()"/>):</para>
/// <code>
///   [0 .. 7]   8 bytes  cryptographic randomness   -> uniqueness, compared last
///   [8 .. 9]   2 bytes  per-process counter        -> orders rows within one millisecond
///   [10 .. 15] 6 bytes  Unix milliseconds, big-endian -> orders rows across milliseconds
/// </code>
///
/// <para>A 48-bit millisecond timestamp does not wrap until the year 10889, and 8 bytes of randomness
/// makes collision across processes a non-issue. Within a single process the counter guarantees strict
/// monotonicity even when thousands of entities are created in the same millisecond.</para>
///
/// <para><b>Not a security token.</b> These Guids leak their creation time and are not unpredictable.
/// Never use one as a password-reset token, session id, or anything an attacker should not be able to
/// guess. For that, use <see cref="RandomNumberGenerator"/> directly.</para>
/// </remarks>
public static class SequentialGuid
{
    /// <summary>
    /// Packed generator state: high 48 bits are the last-issued Unix millisecond,
    /// low 16 bits are the counter within that millisecond. Packing both into one
    /// <see cref="long"/> lets us advance them together with a single CAS.
    /// </summary>
    private static long _state;

    private const int CounterBits = 16;
    private const long CounterMask = (1L << CounterBits) - 1;

    /// <summary>
    /// Creates a new Guid that is greater than every Guid previously returned by this process.
    /// </summary>
    public static Guid NewGuid()
    {
        var (milliseconds, counter) = NextTick();

        Span<byte> bytes = stackalloc byte[16];

        // [0..7] randomness. SQL Server compares these last, so they never affect insert order.
        RandomNumberGenerator.Fill(bytes[..8]);

        // [8..9] intra-millisecond counter, big-endian.
        bytes[8] = (byte)(counter >> 8);
        bytes[9] = (byte)counter;

        // [10..15] 48-bit Unix millisecond timestamp, big-endian: most significant byte first,
        // which is precisely the byte SQL Server compares first.
        bytes[10] = (byte)(milliseconds >> 40);
        bytes[11] = (byte)(milliseconds >> 32);
        bytes[12] = (byte)(milliseconds >> 24);
        bytes[13] = (byte)(milliseconds >> 16);
        bytes[14] = (byte)(milliseconds >> 8);
        bytes[15] = (byte)milliseconds;

        return new Guid(bytes);
    }

    /// <summary>
    /// Recovers the creation timestamp encoded in a Guid produced by <see cref="NewGuid"/>.
    /// Useful when debugging "which of these two rows was written first".
    /// </summary>
    /// <remarks>
    /// Returns nonsense for Guids from any other source - there is no marker bit to check,
    /// so the caller must know the Guid came from here.
    /// </remarks>
    public static DateTimeOffset GetTimestamp(Guid value)
    {
        Span<byte> bytes = stackalloc byte[16];
        if (!value.TryWriteBytes(bytes))
        {
            throw new ArgumentException("Could not read the Guid's bytes.", nameof(value));
        }

        long milliseconds =
            ((long)bytes[10] << 40) |
            ((long)bytes[11] << 32) |
            ((long)bytes[12] << 24) |
            ((long)bytes[13] << 16) |
            ((long)bytes[14] << 8) |
            bytes[15];

        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
    }

    /// <summary>
    /// Advances the packed (millisecond, counter) state by one, lock-free.
    /// </summary>
    private static (long Milliseconds, ushort Counter) NextTick()
    {
        while (true)
        {
            long previous = Interlocked.Read(ref _state);
            long previousMilliseconds = previous >> CounterBits;
            var previousCounter = (ushort)(previous & CounterMask);

            long nowMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            long nextMilliseconds;
            ushort nextCounter;

            if (nowMilliseconds > previousMilliseconds)
            {
                // Normal case: the clock moved on, restart the counter.
                nextMilliseconds = nowMilliseconds;
                nextCounter = 0;
            }
            else if (previousCounter == ushort.MaxValue)
            {
                // 65,536 Guids inside one millisecond. Borrow from the future rather than
                // repeat a value; the clock catches up within the next tick.
                nextMilliseconds = previousMilliseconds + 1;
                nextCounter = 0;
            }
            else
            {
                // Same millisecond, or the wall clock stepped backwards (NTP correction,
                // DST on a misconfigured box). Never regress: hold the timestamp and count up.
                nextMilliseconds = previousMilliseconds;
                nextCounter = (ushort)(previousCounter + 1);
            }

            long next = (nextMilliseconds << CounterBits) | nextCounter;

            if (Interlocked.CompareExchange(ref _state, next, previous) == previous)
            {
                return (nextMilliseconds, nextCounter);
            }
            // Lost the race, another thread advanced the state. Re-read and retry.
        }
    }
}
