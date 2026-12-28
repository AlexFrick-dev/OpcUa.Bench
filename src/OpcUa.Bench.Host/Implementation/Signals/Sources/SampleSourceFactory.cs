namespace OpcUa.Bench.Host.Signals.Sources;

public sealed partial class SampleSourceFactory : ISampleSourceFactory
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

    private sealed partial class Direct : ISampleSource
    {
        private readonly ManualSourceDefinition source;

        public partial Direct(ManualSourceDefinition source)
        {
            this.source = source;
        }

        public partial SignalValue GetValue(long sampleIndex) =>
            source.Points[(int)(sampleIndex % source.Points.Length)];
    }

    private sealed partial class Previous : ISampleSource
    {
        private readonly ManualSourceDefinition source;
        private readonly SignalGrid grid;
        private readonly long sampleCount;

        public partial Previous(ManualSourceDefinition source, SignalGrid grid)
        {
            this.source = source;
            this.grid = grid;
            sampleCount = grid.SampleCount;
        }

        public partial SignalValue GetValue(long sampleIndex)
        {
            long ticks = (sampleIndex % sampleCount) * grid.SampleStep.Ticks;
            return source.Points[(int)(ticks / source.PointStep.Ticks)];
        }
    }

    private sealed partial class Linear : ISampleSource
    {
        private readonly ManualSourceDefinition source;
        private readonly SignalGrid grid;
        private readonly long sampleCount;

        public partial Linear(ManualSourceDefinition source, SignalGrid grid)
        {
            this.source = source;
            this.grid = grid;
            sampleCount = grid.SampleCount;
        }

        public partial SignalValue GetValue(long sampleIndex)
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

    private sealed partial class Constant : ISampleSource
    {
        private readonly SignalValue value;

        public partial Constant(SignalValue value)
        {
            this.value = value;
        }

        public partial SignalValue GetValue(long sampleIndex) => value;
    }

    private sealed partial class Sine : ISampleSource
    {
        private readonly SineSourceDefinition source;
        private readonly long count;
        private readonly double radiansPerSample;

        public partial Sine(SineSourceDefinition source, long count)
        {
            this.source = source;
            this.count = count;
            radiansPerSample = Math.Tau * source.Cycles / count;
        }

        public partial SignalValue GetValue(long sampleIndex) =>
            SignalValue.From(source.Offset + source.Amplitude * Math.Sin((sampleIndex % count) * radiansPerSample));
    }

    private sealed partial class Saw : ISampleSource
    {
        private readonly SawSourceDefinition source;
        private readonly long count;
        private readonly double amplitude;

        public partial Saw(SawSourceDefinition source, long count)
        {
            this.source = source;
            this.count = count;
            amplitude = source.Descending ? -source.Amplitude : source.Amplitude;
        }

        public partial SignalValue GetValue(long sampleIndex)
        {
            double phase = (sampleIndex % count) * (double)source.Cycles % count / count;
            return SignalValue.From(source.Offset + amplitude * (2 * phase - 1));
        }
    }
}
