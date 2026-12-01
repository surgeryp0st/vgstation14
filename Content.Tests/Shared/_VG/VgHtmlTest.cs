using Content.Shared._VG.Chat;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests.Shared._VG;

[TestFixture]
[TestOf(typeof(VgHtml))]
public sealed class VgHtmlTest
{
    [TestCase("plain text", "plain text")]
    [TestCase("<span class='warning'>You feel sick.</span>", "[vgspan=\"warning\"]You feel sick.[/vgspan]")]
    [TestCase("<span class=\"danger big\">Ow!</span>", "[vgspan=\"danger big\"]Ow![/vgspan]")]
    [TestCase("<b>Bold</b> and <i>italic</i>", "[vgspan=\"+b\"]Bold[/vgspan] and [vgspan=\"+i\"]italic[/vgspan]")]
    [TestCase("This is <EM>Urist</EM>!", "This is [vgspan=\"+i\"]Urist[/vgspan]!")]
    [TestCase("<big>Loud</big>", "[vgspan=\"x1.5\"]Loud[/vgspan]")]
    [TestCase("<font color='#ff0000'>red</font>", "[vgspan=\"#ff0000\"]red[/vgspan]")]
    [TestCase("<font color=red>red</font>", "[vgspan=\"#red\"]red[/vgspan]")]
    [TestCase("<span style='color: #00ff00; font-weight: bold'>go</span>", "[vgspan=\"#00ff00 +b\"]go[/vgspan]")]
    [TestCase("line<br>next<br/>last", "line\nnext\nlast")]
    [TestCase("a &lt;b&gt; &amp; c", "a <b> & c")]
    [TestCase("<a href='byond://x'>link</a>", "link")]
    [TestCase("<span class='notice'>unclosed", "[vgspan=\"notice\"]unclosed[/vgspan]")]
    [TestCase("<b><i>both</b> after", "[vgspan=\"+b\"][vgspan=\"+i\"]both[/vgspan][/vgspan] after")]
    [TestCase("stray </span> close", "stray  close")]
    [TestCase("Intro<h1>Title</h1>", "Intro\n[vgspan=\"h1 +b x2\"]Title[/vgspan]")]
    [TestCase("<h2 class='alert'>News</h2>", "[vgspan=\"h2 alert h2.alert +b x1.5\"]News[/vgspan]")]
    [TestCase("<font face='Comic Sans MS'>honk</font>", "[vgspan=\"@comic\"]honk[/vgspan]")]
    [TestCase("<span style=\"font-family: 'Courier New', monospace\">beep</span>", "[vgspan=\"@mono\"]beep[/vgspan]")]
    [TestCase("<font face=Verdana>plain</font>", "plain")]
    public void ConvertsVgHtml(string html, string markup)
    {
        Assert.That(VgHtml.ToMarkup(html), Is.EqualTo(markup));
    }

    [Test]
    public void TextIsEscapedForMarkup()
    {
        // Brackets in text mustn't open SS14 tags.
        Assert.That(VgHtml.ToMarkup("say [color=red]hi"), Is.EqualTo(FormattedMessage.EscapeText("say [color=red]hi")));
    }

    [Test]
    public void EscapedPlayerTextStaysPlain()
    {
        var typed = "<span class='danger'>fake</span>";
        var markup = VgHtml.ToMarkup("<b>Urist</b> says, \"" + VgHtml.Escape(typed) + "\"");
        Assert.That(markup, Is.EqualTo("[vgspan=\"+b\"]Urist[/vgspan] says, \"" + typed + "\""));
        Assert.That(markup, Does.Not.Contain("[vgspan=\"danger\"]"));
    }

    [Test]
    public void BubbleTagsPassThrough()
    {
        var markup = VgHtml.ToMarkup("<span class='name'><BubbleHeader><Name>Urist</Name></BubbleHeader></span> says, \"<BubbleContent>hi</BubbleContent>\"");
        Assert.That(markup, Is.EqualTo("[vgspan=\"name\"][BubbleHeader][Name]Urist[/Name][/BubbleHeader][/vgspan] says, \"[BubbleContent]hi[/BubbleContent]\""));
    }

    [TestCase(":w psst", ",psst")]
    [TestCase("#w psst", ",psst")]
    [TestCase(".w psst", ",psst")]
    [TestCase(":o hello", "; hello")]
    [TestCase("#e fire in engineering", ":e fire in engineering")]
    [TestCase(":e fire", ":e fire")]
    [TestCase("#1 fan", "#1 fan")]
    [TestCase("#hashtag", "#hashtag")]
    [TestCase("hello", "hello")]
    public void VgPrefixes(string typed, string ss14)
    {
        Assert.That(VgChatPrefixes.Normalize(typed), Is.EqualTo(ss14));
    }

    [Test]
    public void ConvertedMarkupParses()
    {
        var markup = VgHtml.ToMarkup("<span class='userdanger'>You are hit by <b>the [baton]</b>!</span>");
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(markup));
    }
}
