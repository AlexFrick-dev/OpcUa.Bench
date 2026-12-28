namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial class SampleSourceFactory
{
    public partial ISampleSource Create(SignalDefinition signal) => Create(signal.Source, signal.Grid);

    public partial ISampleSource Create(SignalWaveform waveform) => Create(waveform.Source, waveform.Grid);

    private static ISampleSource Create(SignalSourceDefinition source, SignalGrid grid) => source switch
    {
        ManualSourceDefinition { Points.Length: 1 } manual => new Constant(manual.Points[0]),
        ManualSourceDefinition manual when manual.PointStep == grid.SampleStep => new Direct(manual),
        ManualSourceDefinition { Interpolation: InterpolationMode.Previous } manual =>
            new Previous(manual, grid),
        ManualSourceDefinition { Interpolation: InterpolationMode.Linear } manual =>
            new Linear(manual, grid),
        ConstantSourceDefinition constant => new Constant(SignalValue.From(constant.Value)),
        SineSourceDefinition sine => new Sine(sine, grid.SampleCount),
        SawSourceDefinition saw => new Saw(saw, grid.SampleCount),
        _ => throw new NotSupportedException($"Неизвестный источник {source.GetType().Name}.")
    };

    private sealed class Direct(ManualSourceDefinition source) : ISampleSource
    {
        SignalValue ISampleSource.GetValue(long sampleIndex) =>
            source.Points[(int)(sampleIndex % source.Points.Length)];
    }

    private sealed class Previous(ManualSourceDefinition source, SignalGrid grid) : ISampleSource
    {
        private readonly long sampleCount = grid.SampleCount;

        SignalValue ISampleSource.GetValue(long sampleIndex)
        {
            long ticks = (sampleIndex % sampleCount) * grid.SampleStep.Ticks;
            return source.Points[(int)(ticks / source.PointStep.Ticks)];
        }
    }

    private sealed class Linear(ManualSourceDefinition source, SignalGrid grid) : ISampleSource
    {
        private readonly long sampleCount = grid.SampleCount;

        SignalValue ISampleSource.GetValue(long sampleIndex)
        {
            long ticks = (sampleIndex % sampleCount) * grid.SampleStep.Ticks;
            int left = (int)Math.DivRem(ticks, source.PointStep.Ticks, out long remainder);
            if (remainder == 0)
                return source.Points[left];

            // За последней опорной точкой следует первая точка следующего периода.
            int right = left + 1 == source.Points.Length ? 0 : left + 1;
            double fraction = (double)remainder / source.PointStep.Ticks;
            double a = source.Points[left].AsDouble();
            double b = source.Points[right].AsDouble();
            return SignalValue.From(double.Lerp(a, b, fraction));
        }
    }

    private sealed class Constant(SignalValue value) : ISampleSource
    {
        SignalValue ISampleSource.GetValue(long sampleIndex) => value;
    }

    private sealed class Sine(SineSourceDefinition source, long count) : ISampleSource
    {
        private readonly double radiansPerSample = Math.Tau * source.Cycles / count;

        SignalValue ISampleSource.GetValue(long sampleIndex) =>
            SignalValue.From(source.Offset + source.Amplitude * Math.Sin((sampleIndex % count) * radiansPerSample));
    }

    private sealed class Saw(SawSourceDefinition source, long count) : ISampleSource
    {
        private readonly double amplitude = source.Descending ? -source.Amplitude : source.Amplitude;

        SignalValue ISampleSource.GetValue(long sampleIndex)
        {
            double phase = (sampleIndex % count) * (double)source.Cycles % count / count;
            return SignalValue.From(source.Offset + amplitude * (2 * phase - 1));
        }
    }
}
