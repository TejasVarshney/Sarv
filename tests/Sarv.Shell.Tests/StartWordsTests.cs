using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class StartWordsTests
{
    [Fact]
    public void Without_words_it_is_the_students_own() => Assert.Equal(new(SarvFolders.Real, false), StartWords.Read([]));

    [Fact]
    public void A_check_has_a_folder_of_its_own() =>
        Assert.Equal(new(new(@"C:\check\private", @"C:\check\saved"), true), StartWords.Read(["--folder", @"C:\check", "--obey"]));

    /// <summary>The orders can delete everything and ask questions, and nobody is asked before.</summary>
    [Fact]
    public void Orders_never_work_on_what_the_student_has() => Assert.Equal(new(SarvFolders.Real, false), StartWords.Read(["--obey"]));

    [Fact]
    public void A_folder_without_a_name_is_no_folder() => Assert.Equal(new(SarvFolders.Real, false), StartWords.Read(["--obey", "--folder"]));
}
