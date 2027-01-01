using Sarv.Core.Settings;
using Sarv.Fakes;

namespace Sarv.Shell.Testing;

internal static class StandIns
{
    /// <summary>Stand-ins for everything but the settings. Nothing is recorded, captured or sent, and nothing is downloaded.</summary>
    /// <param name="folder">Where nothing is, so that the speech model is missing.</param>
    public static Parts Make(ISettingsStore settings, string folder)
    {
        var time = TimeProvider.System;
        return new(
            new FakeTalkKey(), new FakeMicrophone(time), new FakeRecognizer(time), new FakeScreenReader(), new FakeElementFinder(), new FakeSpeaker(time),
            new FakeDrawingStage(time), new FakeBoardStage(time), new FakeTutor(time), settings, new FakeSecretStore(), new FakeAiChecks(),
            new(folder, null, new HalfAFile(), Timeout.InfiniteTimeSpan, Logic.SpeechFiles.About));
    }

    /// <summary>Gives 40% of the file, and then nothing more.</summary>
    private sealed class HalfAFile : HttpMessageHandler
    {
        private const int Whole = 1_000_000;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new StreamContent(new Body());
            content.Headers.ContentLength = Whole;
            return Task.FromResult(new HttpResponseMessage { Content = content });
        }

        private sealed class Body() : MemoryStream(new byte[Whole * 4 / 10])
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
            {
                if (Position == Length)
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }

                return await base.ReadAsync(buffer, ct);
            }
        }
    }
}
