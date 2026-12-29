using FluentAssertions;

using WinEnvEdit.Core.Models;

using Xunit;

namespace WinEnvEdit.Tests.Models;

public class ScreenRectTests {
  private static readonly ScreenRect Work = new(0, 0, 2560, 1392);

  [Fact]
  public void Onto_RectOnWork_StaysPut() =>
    new ScreenRect(300, 200, 1900, 1100).Onto(Work, 1280, 720).Should().Be(new ScreenRect(300, 200, 1900, 1100));

  [Fact]
  public void Onto_RectMostlyOffWork_MovesWhollyOnto() =>
    new ScreenRect(2400, 200, 4000, 1100).Onto(Work, 1280, 720).Should().Be(new ScreenRect(960, 200, 2560, 1100));

  [Fact]
  public void Onto_RectLargerThanWork_ShrinksToWork() =>
    new ScreenRect(-8, -8, 2568, 1400).Onto(Work, 1280, 720).Should().Be(Work);

  [Fact]
  public void Onto_WorkSmallerThanLeastSize_KeepsLeastSizeWithTopLeftOnWork() =>
    new ScreenRect(0, 0, 1280, 720).Onto(new ScreenRect(0, 25, 1280, 720), 1280, 720)
      .Should().Be(new ScreenRect(0, 25, 1280, 745));

  [Fact]
  public void Centered_Size_IsInTheMiddleOfWork() =>
    ScreenRect.Centered(new ScreenRect(-1920, 40, 0, 1080), 1280, 720).Should().Be(new ScreenRect(-1600, 200, -320, 920));
}
