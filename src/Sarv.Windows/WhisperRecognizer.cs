using System.Text;
using System.Text.RegularExpressions;
using Sarv.Core.Listening;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Sarv.Windows;

/// <summary>
/// Turns speech into text on this PC with Whisper. It finds out the language by itself. It uses the graphics card
/// where it can, and the processor otherwise.
/// </summary>
public sealed partial class WhisperRecognizer : ISpeechRecognizer
{
    private const int SamplesPerSecond = 16_000;

    /// <summary>Whisper makes up words when it hears nothing, so quieter sound than this is not given to it.</summary>
    private const float Silence = 0.01f;

    /// <summary>The engine's own default is 4, however many the processor has.</summary>
    private static readonly int Threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 12);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly string _modelPath;
    private readonly bool _useGraphicsCard;
    private WhisperFactory? _factory;
    private WhisperProcessor? _processor;

    /// <param name="modelPath">A multilingual ggml model file.</param>
    /// <param name="useGraphicsCard">False to measure the processor alone.</param>
    public WhisperRecognizer(string modelPath, bool useGraphicsCard = true) =>
        (_modelPath, _useGraphicsCard) = (modelPath, useGraphicsCard);

    /// <summary>Loads the model and runs it once, so that the first real sentence is not slowed down.</summary>
    public async Task WarmUpAsync(CancellationToken ct)
    {
        await _oneAtATime.WaitAsync(ct);
        try
        {
            await RunAsync(new float[SamplesPerSecond], ct);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    /// <summary>The words that were said, or empty text if none were.</summary>
    /// <param name="mono16k">One channel, 16,000 samples a second, from -1 to 1.</param>
    public async Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct)
    {
        if (IsSilent(mono16k.Span))
        {
            return "";
        }

        await _oneAtATime.WaitAsync(ct);
        try
        {
            return WordsIn(await RunAsync(mono16k, ct));
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _oneAtATime.WaitAsync();
        if (_processor is not null)
        {
            await _processor.DisposeAsync();
        }

        _factory?.Dispose();
        _oneAtATime.Dispose();
    }

    /// <summary>The spoken words. Sound that Whisper cannot read can come out as endless signs without a single letter.</summary>
    internal static string WordsIn(string whisper)
    {
        var text = NotSpeech().Replace(whisper, "").Trim();
        return text.Any(char.IsLetterOrDigit) ? text : "";
    }

    /// <summary>
    /// Notes such as [BLANK_AUDIO] or (music), which Whisper writes for sounds that are not words: the well-known ones
    /// anywhere, and any words in brackets that are all there is. Other brackets may be maths or part of a question.
    /// </summary>
    [GeneratedRegex(
        @"[\[(]\s*(blank_audio|silence|(\w+ )?(music|noise|applause|laughter)( playing)?|laugh(s|ing)|cough(s|ing)|sigh(s|ing)|inaudible|speaking( in)?( a)? foreign language|foreign)\s*[\])]"
        + @"|^\s*[\[(][\p{L}\p{M}_\s]{4,}[\])]\s*$|♪", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotSpeech();

    private static bool IsSilent(ReadOnlySpan<float> samples)
    {
        foreach (var sample in samples)
        {
            if (Math.Abs(sample) > Silence)
            {
                return false;
            }
        }

        return true;
    }

    private async Task<string> RunAsync(ReadOnlyMemory<float> samples, CancellationToken ct)
    {
        if (_processor is null)
        {
            RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu];
            _factory = await Task.Run(() => WhisperFactory.FromPath(_modelPath, new WhisperFactoryOptions { UseGpu = _useGraphicsCard }), ct);
            _processor = _factory.CreateBuilder().WithLanguageDetection().WithNoContext().WithTemperatureInc(0).WithThreads(Threads).Build();
        }

        var text = new StringBuilder();
        await foreach (var segment in _processor.ProcessAsync(samples, ct))
        {
            text.Append(segment.Text);
        }

        return text.ToString();
    }
}
