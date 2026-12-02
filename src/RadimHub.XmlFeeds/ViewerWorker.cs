using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed partial class WorkerClient
{
    internal async Task<ViewerFooter> CaptureViewerAsync(Stream source, ViewerTape tape, AcquisitionLimits limits,
        WorkerProgress progress, CancellationToken cancellation)
    {
        var exchange = new ViewerExchange(tape);
        progress.BeginAttempt();
        await ExchangeAsync(source, limits, progress, cancellation, exchange).ConfigureAwait(false);
        return exchange.Result!;
    }

    private sealed class ViewerExchange(ViewerTape tape) : WorkerExchange
    {
        internal override string Magic => "RHV1";
        internal ViewerFooter? Result;

        internal override async Task<VerifiedXml> Receive(Stream pipe, byte[] header, long maximum,
            WorkerProgress live, CancellationToken ct)
        {
            byte[] identity = new byte[20];
            await pipe.ReadExactlyAsync(identity, ct).ConfigureAwait(false);
            if (!identity.AsSpan().SequenceEqual(header.AsSpan(0, 20))) throw new InvalidDataException("ViewerProtocol");
            var wire = new MappingWire(pipe, ViewerCapture.WireBytes, lastType: MappingWire.Statistics);
            bool finishing = false;
            while (true)
            {
                var (type, bytes) = await wire.ReadAsync(ct).ConfigureAwait(false);
                switch (type)
                {
                    case ViewerCapture.Events when !finishing:
                        tape.Append(bytes, ct);
                        break;
                    case MappingWire.Statistics when !finishing:
                        tape.AddPath(MappingWire.Decode<NodePath>(bytes));
                        break;
                    case MappingWire.Progress when !finishing:
                        var next = MappingWire.Decode<long>(bytes);
                        if (next <= live.ParsedBytes || next > maximum) throw new InvalidDataException("ViewerProtocol");
                        live.ReportParsed(next);
                        break;
                    case MappingWire.Path:
                        finishing = true;
                        tape.AddStatistics(MappingWire.Decode<PathStatistics>(bytes));
                        break;
                    case MappingWire.Failure:
                        var code = MappingWire.Decode<string>(bytes);
                        throw new XmlProcessingException(code is "Depth" or "DocumentBytes" or "DocumentCharacters" or
                            "Attributes" or "Events" or "Paths" or "NameCharacters" or "PathCharacters" or "ValueLength" or
                            "ViewerNodes" ? "ViewerLimit" : "ViewerInvalidXml");
                    case MappingWire.End when finishing:
                        var result = MappingWire.Decode<ViewerFooter>(bytes);
                        tape.Verify(result, maximum);
                        if (await pipe.ReadAsync(identity.AsMemory(0, 1), ct).ConfigureAwait(false) != 0)
                            throw new InvalidDataException("ViewerProtocol");
                        Result = result;
                        return new(result.Hash, result.Bytes, result.Nodes, result.Paths);
                    default:
                        throw new InvalidDataException("ViewerProtocol");
                }
            }
        }
    }
}
