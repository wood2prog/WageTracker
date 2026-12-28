namespace WageTracker.Domain.TimeOff;

/// <summary>What happens to vacation days left at the end of the year. Someone who leaves is always paid for theirs.</summary>
public enum UnusedVacation
{
    /// <summary>They are paid out in the last pay period of the year.</summary>
    PaidOut,

    /// <summary>They are added to the next year's days.</summary>
    CarriedOver,

    /// <summary>They are lost.</summary>
    Expires,
}
