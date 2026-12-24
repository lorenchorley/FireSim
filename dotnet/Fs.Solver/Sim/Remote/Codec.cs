// src/sim/remote/codec.ts: the binary frames of the link.
namespace Fs.Solver.Sim.Remote;

public abstract class WireControl : WireMessage
{
    public sealed class Ping : WireControl
    {
        public override string Type => "ping";
        public required double T { get; set; }
    }

    public sealed class Pong : WireControl
    {
        public override string Type => "pong";
        public required double T { get; set; }
    }
}

public sealed class CodecError : Exception
{
    public CodecError(string message) : base(message) { }
}

public sealed class DecodeLimits
{
    public int? MaxHeaderBytes { get; set; }
    public int? MaxArrays { get; set; }
}

public static class Codec
{
    public const int MaxArrays = 4096;
    public static int MaxHeaderBytes => throw new NotImplementedException();

    public static byte[] EncodeValue(object? value) => throw new NotImplementedException();
    public static byte[] EncodeMessage(WireMessage msg) => throw new NotImplementedException();
    public static object? DecodeValue(byte[] bytes, DecodeLimits? limits = null) => throw new NotImplementedException();
    public static WireMessage DecodeMessage(byte[] bytes, DecodeLimits? limits = null) => throw new NotImplementedException();
}
