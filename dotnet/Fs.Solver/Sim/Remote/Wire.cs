// src/sim/remote/wire.ts: the constants of the link.
namespace Fs.Solver.Sim.Remote;

public static class Link
{
    public const int LinkProtocol = 2;
    public const string TooBigMessage = "This scenario is too big for the desktop's free memory.";
    public const string TooManyChangesMessage = "The desktop cannot keep more fires or changes for this run.";
    public const string TooManyEmbersMessage = "The desktop does not have the memory for that many embers.";

    /// <summary>CLOSE: the socket close codes.</summary>
    public static class Close
    {
        public const int Normal = 1000;
        public const int Away = 1001;
        public const int Policy = 1008;
        public const int Failed = 1011;
        public const int BadHello = 4400;
        public const int WrongCode = 4401;
        public const int BadProtocol = 4426;
        public const int RateLimited = 4429;
        public const int NoSession = 4503;
    }
}
