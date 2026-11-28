using ViggoPlus.Core;
using Xunit;

namespace ViggoPlus.Tests;

public class UpdateTests
{
    [Fact]
    public void HighlightsAreTheFirstBulletsCutShort()
    {
        var notes = "## Nyt\n\n- **Venner**: se hvad dine venner har nu.\n- Ugeoversigt med alle timer, ligesom på Mac\n- Hurtigere synk. Mindre strøm\n- Fjerde punkt\n";
        Assert.Equal(["Venner", "Ugeoversigt med alle timer", "Hurtigere synk"], UpdateNotes.Highlights(notes));
        Assert.Empty(UpdateNotes.Highlights(null));
        Assert.Equal(58 + 1, UpdateNotes.Highlights("- " + new string('a', 80))[0].Length);
    }
}
