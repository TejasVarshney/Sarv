using Sarv.Core.Ai;

namespace Sarv.AI.Programs;

/// <summary>A folder for one talk with an agent, with an empty folder inside it for an agent to run in.</summary>
internal sealed class TalkFolder
{
    private TalkFolder(string path) => (Path, Empty) = (path, Directory.CreateDirectory(System.IO.Path.Combine(path, "empty")).FullName);

    public string Path { get; }

    public string Empty { get; }

    /// <summary>Makes a folder and starts a talk in it, which has to delete it at its end. If the start fails, it is deleted at once.</summary>
    public static async Task<T> UseAsync<T>(string privateFolder, string connection, Func<TalkFolder, Task<T>> start)
    {
        TalkFolder? folder = null;
        try
        {
            folder = new(System.IO.Path.Combine(privateFolder, connection, Guid.NewGuid().ToString("N")));
            return await start(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            folder?.Delete();
            throw new AiException(AiFailure.Unknown, $"The app cannot write to its own folder. {e.Message}");
        }
        catch
        {
            folder?.Delete();
            throw;
        }
    }

    public void Delete()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An empty folder left behind does no harm.
        }
    }
}
