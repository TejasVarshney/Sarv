using System.Runtime.CompilerServices;
using Anthropic;
using Anthropic.Helpers;
using Anthropic.Models.Messages;
using Sarv.Core.Ai;

namespace Sarv.AI.AnthropicApi;

/// <summary>
/// A talk that this app keeps and sends again with every question. The provider refuses a talk whose earlier part
/// was changed, so it only grows, or is forgotten as a whole.
/// </summary>
internal sealed class AnthropicConversation(Func<string> key, Func<string, AnthropicClient> open, AiOptions options) : IAiConversation
{
    /// <summary>A request may be 32 MB at most. This leaves room for the next picture.</summary>
    private const int MostPictureText = 20_000_000;

    /// <summary>Holds the thinking too, which comes first. An answer is far shorter.</summary>
    private const int MostTokens = 16_000;

    private readonly List<MessageParam> _talk = [];
    private AnthropicClient? _client;
    private string? _clientKey;
    private string? _talkKey;
    private int _pictureText;
    private bool _wasForgotten;

    public bool Remembers => !_wasForgotten && (_talk.Count == 0 || IsSameKey());

    public async IAsyncEnumerable<string> SendAsync(AiTurn turn, [EnumeratorCancellation] CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var now = key();
        if (_talkKey != now)
        {
            // What the AI thought can only be read by the account it was thought in.
            Forget();
        }

        var question = Question(turn);
        var client = Client(now);
        var whole = new MessageContentAggregator();
        await using var events = client.Messages.CreateStreaming(Request(question), ct).CollectAsync(whole).GetAsyncEnumerator(ct);
        while (true)
        {
            string? text = null;
            try
            {
                if (!await events.MoveNextAsync())
                {
                    break;
                }

                if (events.Current.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var piece))
                {
                    text = piece.Text;
                }
            }
            catch (Exception e) when (AnthropicFailure.Of(e, now, ct) is { } failure)
            {
                if (AnthropicFailure.IsNotAccepted(e))
                {
                    Forget();
                }

                throw failure;
            }

            if (!string.IsNullOrEmpty(text))
            {
                yield return text;
            }
        }

        ct.ThrowIfCancellationRequested();
        Keep(question, Finished(whole), turn, now);
    }

    public ValueTask DisposeAsync()
    {
        _client?.Dispose();
        return default;
    }

    private static MessageParam Question(AiTurn turn)
    {
        var content = new List<ContentBlockParam>();
        if (turn.Image is { } image)
        {
            content.Add(new ImageBlockParam
            {
                Source = new Base64ImageSource { Data = Convert.ToBase64String(image.Png), MediaType = MediaType.ImagePng },
            });
        }

        content.Add(new TextBlockParam { Text = turn.Text });
        return new UserMessageParam { Content = content };
    }

    /// <summary>The answer, once it is known to be whole.</summary>
    private static Message Finished(MessageContentAggregator whole)
    {
        var message = whole.Message();
        return message.StopReason?.Raw() switch
        {
            "end_turn" or "stop_sequence" => message,
            "refusal" => throw new AiException(AiFailure.Refused, "The AI declined to answer."),
            "max_tokens" or "model_context_window_exceeded" => throw new AiException(AiFailure.Stopped, "The answer grew too long."),
            var other => throw new AiException(AiFailure.Unknown, $"The answer ended with '{other}'."),
        };
    }

    /// <summary>Everything up to the newest question is marked, so the provider can read it from its cache next time.</summary>
    private MessageCreateParams Request(MessageParam question) => new()
    {
        Model = options.Model,
        MaxTokens = MostTokens,
        System = new List<TextBlockParam> { new() { Text = options.Instructions, CacheControl = new CacheControlEphemeral() } },
        Messages = [.. _talk, question],
        CacheControl = new CacheControlEphemeral(),
        OutputConfig = new OutputConfig { Effort = Effort.Low },
    };

    /// <summary>Kept between questions, because opening a new connection takes time.</summary>
    private AnthropicClient Client(string now)
    {
        if (_client is null || _clientKey != now)
        {
            _client?.Dispose();
            (_client, _clientKey) = (open(now), now);
        }

        return _client;
    }

    private void Keep(MessageParam question, Message answer, AiTurn turn, string now)
    {
        _talk.Add(question);
        _talk.Add(new AssistantMessageParam { Content = answer.Content.Select(b => new ContentBlockParam(b.Json)).ToList() });
        _talkKey = now;
        _wasForgotten = false;
        _pictureText += (turn.Image?.Png.Length ?? 0) / 3 * 4;
        if (_pictureText > MostPictureText)
        {
            Forget();
        }
    }

    private void Forget()
    {
        _wasForgotten |= _talk.Count > 0;
        _talk.Clear();
        _pictureText = 0;
        _talkKey = null;
    }

    private bool IsSameKey()
    {
        try
        {
            return key() == _talkKey;
        }
        catch (AiException)
        {
            return false;
        }
    }
}
