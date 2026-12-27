namespace CoodszCoopCompat;

// The host's rules for recruitment orders. No game or network types, so the server handler and
// the tests share the same decisions.
internal static class GarrisonRecruitmentSync
{
    // True when this connection already applied or answered this sequence for that fief.
    internal static bool IsDuplicateSequence(int lastSequence, int sequence) =>
        sequence > 0 && sequence <= lastSequence;

    // Between ticks the host keeps one order per connection and fief. An older order that
    // arrives late must not replace a newer one that is already waiting.
    internal static bool KeepsWaitingOrder(int waitingSequence, int incomingSequence) =>
        incomingSequence > 0 && waitingSequence > incomingSequence;

    // A new recruitment limit must be one IG's own panel could have put on the fief. bound is
    // what its slider and its reset can write there, and a copy button writes a limit the host
    // showed this player for another fief. A higher limit already on a fief stays as it is.
    // It just cannot be set from a player's PC. The highest number there is is never taken,
    // also when a host config holds it and the host showed it.
    internal static bool TakesLimit(int value, int bound, int highestShown) =>
        value != int.MaxValue && (value <= bound || value <= highestShown);

    // A change is written only while the host still has the value the player started from,
    // and only the first time its sequence is seen.
    internal static bool Applies(int[] values, int field, int expected, bool duplicate) =>
        !duplicate && field > 0 && field <= values.Length && values[field - 1] == expected;
}
