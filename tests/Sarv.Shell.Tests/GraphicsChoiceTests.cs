using Sarv.Shell.Logic;

namespace Sarv.Shell.Tests;

public class GraphicsChoiceTests
{
    private const string Intel = @"PCI\VEN_8086&DEV_A788&SUBSYS_8C5A103C&REV_04";
    private const string Nvidia = @"PCI\VEN_10DE&DEV_2D19&SUBSYS_8C5A103C&REV_A1";

    [Fact]
    public void The_drivers_choice_is_overruled_only_when_another_card_drives_every_screen()
    {
        Assert.True(GraphicsChoice.AsksForTheScreensCard([Intel]));
        Assert.True(GraphicsChoice.AsksForTheScreensCard([Intel, Intel]));
        Assert.False(GraphicsChoice.AsksForTheScreensCard([Nvidia]));
        Assert.False(GraphicsChoice.AsksForTheScreensCard([Intel, Nvidia]));
    }

    [Fact]
    public void Nothing_is_asked_for_when_the_screens_cards_are_not_known() => Assert.False(GraphicsChoice.AsksForTheScreensCard([]));
}
