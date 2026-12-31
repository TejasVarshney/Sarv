namespace Sarv.Shell.Logic;

/// <summary>What Sarv was started with.</summary>
/// <param name="Folders">Another folder is for checks, so that they never touch what the student has.</param>
/// <param name="Obeys">Whether it does what the check that started it says. Never with the student's own folders: nobody would be asked before.</param>
internal sealed record StartWords(SarvFolders Folders, bool Obeys)
{
    public static StartWords Read(string[] words) => words is ["--folder", var folder, ..]
        ? new(new(Path.Combine(folder, "private"), Path.Combine(folder, "saved")), words.Contains("--obey"))
        : new(SarvFolders.Real, false);
}
