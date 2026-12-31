namespace Sarv.Windows.Tests;

/// <summary>In the real Credential Manager, under a name of their own that is removed again.</summary>
public sealed class CredentialStoreTests : IDisposable
{
    private readonly string _name = $"test-{Guid.NewGuid():N}";
    private readonly CredentialStore _store = new("Sarv.Tests/");

    public void Dispose() => _store.Delete(_name);

    [Fact]
    public void A_secret_can_be_written_and_read()
    {
        _store.Write(_name, "sk-क्षेत्र-123");
        Assert.True(_store.Has(_name));
        Assert.Equal("sk-क्षेत्र-123", _store.Read(_name));
        Assert.Equal("sk-क्षेत्र-123", new CredentialStore("Sarv.Tests/").Read(_name));
    }

    [Fact]
    public void Writing_again_replaces_it()
    {
        _store.Write(_name, "a much longer secret");
        _store.Write(_name, "short");
        Assert.Equal("short", _store.Read(_name));
    }

    [Fact]
    public void A_deleted_or_missing_secret_is_null()
    {
        Assert.Null(_store.Read(_name));
        Assert.False(_store.Has(_name));
        _store.Write(_name, "x");
        _store.Delete(_name);
        Assert.Null(_store.Read(_name));
        _store.Delete(_name);
    }

    [Fact]
    public void Another_prefix_does_not_see_it()
    {
        _store.Write(_name, "x");
        Assert.Null(new CredentialStore("Sarv.Tests.Other/").Read(_name));
    }

    [Fact]
    public void A_secret_is_not_in_any_exception_text()
    {
        // Windows keeps 2560 bytes at most.
        var secret = string.Concat(Enumerable.Repeat("s3cret", 1000));
        var e = Assert.ThrowsAny<Exception>(() => _store.Write(_name, secret));
        Assert.DoesNotContain("s3cret", e.ToString(), StringComparison.Ordinal);
        Assert.Null(_store.Read(_name));
    }
}
