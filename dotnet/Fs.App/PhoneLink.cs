// The phone link of a program on a computer: a phone on the same network opens the page of this program and lets this computer
// calculate (Fs.Host). A shell that can do it registers an IPhoneLink; Settings then shows the switch (PhoneLinkSection).
// It is off at every start of the program, and nothing listens on the network until the user switches it on.
namespace Fs.App;

public sealed record PhoneLinkState
{
    public bool On { get; init; }
    /// <summary>Starting or stopping.</summary>
    public bool Busy { get; init; }
    /// <summary>The FireSim application of a phone may connect too, besides the page that this computer serves.</summary>
    public bool AppAllowed { get; init; }
    /// <summary>What a phone's browser opens; the code is in it.</summary>
    public IReadOnlyList<string> PageAddresses { get; init; } = [];
    /// <summary>What a person types in the FireSim application: this computer's addresses, without the code.</summary>
    public IReadOnlyList<string> HostAddresses { get; init; } = [];
    public string? Code { get; init; }
    /// <summary>Why it is not on, in words.</summary>
    public string? Problem { get; init; }
}

public interface IPhoneLink
{
    PhoneLinkState State { get; }
    /// <summary>Raised on any thread.</summary>
    event Action? Changed;
    Task TurnOn(bool allowApp);
    Task TurnOff();
}
