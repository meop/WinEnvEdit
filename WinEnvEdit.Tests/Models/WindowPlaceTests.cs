using FluentAssertions;

using WinEnvEdit.Core.Models;

using Xunit;

namespace WinEnvEdit.Tests.Models;

public class WindowPlaceTests {
  [Fact]
  public void Parse_FormattedPlace_RoundTrips() {
    var place = new WindowPlace(-1920, 40, -100, 1120, true);

    WindowPlace.Parse(place.Format()).Should().Be(place);
  }

  [Fact]
  public void Format_Place_IsFiveNumbers() =>
    new WindowPlace(10, 20, 1930, 1100, false).Format().Should().Be("10 20 1930 1100 0");

  [Theory]
  [InlineData("")]
  [InlineData("10 20 1930 1100")]
  [InlineData("10 20 1930 1100 0 0")]
  [InlineData("10 20 x 1100 0")]
  [InlineData("10 20 10 1100 0")]
  [InlineData("10 1100 1930 20 0")]
  [InlineData("10 20 1930 1100 2")]
  [InlineData("-2147483648 0 2147483647 100 0")]
  public void Parse_InvalidText_ReturnsNull(string text) => WindowPlace.Parse(text).Should().BeNull();
}
