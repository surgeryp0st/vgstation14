using System.Collections.Generic;
using System.Linq;
using Content.Shared._VG.VGUI;
using Content.Shared._VG.VGUI.Templates;
using NUnit.Framework;

namespace Content.Tests.Shared._VG;

[TestFixture]
[TestOf(typeof(VgUiTemplate))]
public sealed class VgUiTemplateTest
{
    private static VgUiValue Data()
    {
        return VgUiValue.Map(new Dictionary<string, VgUiValue>
        {
            ["name"] = VgUiValue.Of("Canister"),
            ["pressure"] = VgUiValue.Of(101.325),
            ["valveOpen"] = VgUiValue.False,
            ["count"] = VgUiValue.Of(1234567),
            ["empty"] = VgUiValue.Of(""),
            ["tanks"] = VgUiValue.List(new List<VgUiValue>
            {
                VgUiValue.Map(new() { ["name"] = VgUiValue.Of("Oxygen"), ["amount"] = VgUiValue.Of(3) }),
                VgUiValue.Map(new() { ["name"] = VgUiValue.Of("air"), ["amount"] = VgUiValue.Of(1) }),
                VgUiValue.Map(new() { ["name"] = VgUiValue.Of("Nitrogen"), ["amount"] = VgUiValue.Of(2) }),
            }),
            ["holding"] = VgUiValue.Map(new() { ["pressure"] = VgUiValue.Of(50) }),
            ["markup"] = VgUiValue.Of("<b>[color=red]x</b>"),
        });
    }

    private static string Eval(string expr, VgUiContext? ctx = null)
    {
        var scope = new VgUiScope(Data(), ctx ?? new VgUiContext());
        return VgUiExpr.Parse(expr).Eval(scope).AsText();
    }

    private static string Render(string template, VgUiContext? ctx = null)
    {
        var nodes = VgUiTemplate.Parse(template).Evaluate(Data(), ctx ?? new VgUiContext());
        return string.Concat(nodes.Select(n => n.ToString()));
    }

    [TestCase("5 & 1", "1")]
    [TestCase("6 & 1 == 0", "0")]
    [TestCase("name", "Canister")]
    [TestCase("data.name", "Canister")]
    [TestCase("holding.pressure", "50")]
    [TestCase("tanks[1].name", "air")]
    [TestCase("tanks.length", "3")]
    [TestCase("name.length", "8")]
    [TestCase("missing.deeper", "")]
    [TestCase("1 + 2 * 3", "7")]
    [TestCase("(1 + 2) * 3", "9")]
    [TestCase("10 % 4", "2")]
    [TestCase("'a' + 1", "a1")]
    [TestCase("name + ' ' + pressure", "Canister 101.325")]
    [TestCase("-pressure", "-101.325")]
    [TestCase("!valveOpen", "true")]
    [TestCase("valveOpen ? 'open' : 'shut'", "shut")]
    [TestCase("pressure > 100 && pressure < 200", "true")]
    [TestCase("empty || 'default'", "default")]
    [TestCase("missing ?? 'none'", "none")]
    [TestCase("0 ?? 'none'", "0")]
    [TestCase("1 == '1'", "true")]
    [TestCase("1 === '1'", "false")]
    [TestCase("null == 0", "false")]
    [TestCase("true == 1", "true")]
    [TestCase("'b' > 'a'", "true")]
    [TestCase("round(pressure)", "101")]
    [TestCase("pressure | round:1", "101.3")]
    [TestCase("2.5 | round", "3")]
    [TestCase("helper.round(pressure)", "101")]
    [TestCase("count | number", "1,234,567")]
    [TestCase("format('{0} of {1}', 1, 'two')", "1 of two")]
    [TestCase("clamp(150, 0, 100)", "100")]
    [TestCase("percent(25, 0, 50)", "50")]
    [TestCase("len(tanks)", "3")]
    [TestCase("[1, 2, 3].length", "3")]
    [TestCase("{'relabel' : 1}.relabel", "1")]
    [TestCase("contains(name, 'nist')", "true")]
    [TestCase("tanks | sortby:'name' | take:1", "[object]")]
    [TestCase("(tanks | sortby:'name')[0].name", "air")]
    [TestCase("(tanks | sortby:'amount')[0].name", "air")]
    [TestCase("(tanks | search:'name':'GEN').length", "2")]
    [TestCase("(tanks | search:'name':'').length", "3")]
    [TestCase("(tanks | where:'amount':2)[0].name", "Nitrogen")]
    [TestCase("dangerToClass(1)", "average")]
    [TestCase("xor(5, 1)", "4")]
    [TestCase("1 / 3", "0.3333333333")]
    public void Expressions(string expr, string expected)
    {
        Assert.That(Eval(expr), Is.EqualTo(expected));
    }

    [Test]
    public void UnknownFunctionReportsError()
    {
        var ctx = new VgUiContext();
        Assert.That(Eval("nope(1)", ctx), Is.EqualTo(""));
        Assert.That(ctx.Errors, Has.Count.EqualTo(1));
    }

    [TestCase("1 +")]
    [TestCase("(1")]
    [TestCase("'unterminated")]
    [TestCase("a | 3")]
    public void BadExpressionsThrow(string expr)
    {
        Assert.Throws<VgUiTemplateException>(() => VgUiExpr.Parse(expr));
    }

    [Test]
    public void TextAndValues()
    {
        Assert.That(Render("Pressure: {{pressure | round:1}} kPa"), Is.EqualTo("Pressure: 101.3 kPa"));
        Assert.That(Render("a\n   b\t c"), Is.EqualTo("a b c"));
        Assert.That(Render("x&nbsp;y &amp; &lt;z&gt;"), Is.EqualTo("x y & <z>"));
        // Values are text: markup in data stays as written.
        Assert.That(Render("<b>{{markup}}</b>"), Is.EqualTo("<b><b>[color=red]x</b></b>"));
        var node = VgUiTemplate.Parse("<b>{{markup}}</b>").Evaluate(Data(), new VgUiContext()).Single();
        Assert.That(node.Children.Single().IsText);
        Assert.That(node.Children.Single().Text, Is.EqualTo("<b>[color=red]x</b>"));
        // vg13 style
        Assert.That(Render("{{:data.name}}/{{>data.name}}"), Is.EqualTo("Canister/Canister"));
        Assert.That(Render("<!-- a comment --> after"), Is.EqualTo(" after"));
    }

    [Test]
    public void Tags()
    {
        Assert.That(Render("<row label=\"Tank {{name}}\"><button act=\"eject\" arg-slot=\"1\">Eject</button></row>"),
            Is.EqualTo("<row label=\"Tank Canister\"><button act=\"eject\" arg-slot=\"1\">Eject</button></row>"));

        var bar = VgUiTemplate.Parse("<bar value=\"{{pressure}}\" min=0 max='200' wide/>")
            .Evaluate(Data(), new VgUiContext()).Single();
        Assert.That(bar.Tag, Is.EqualTo("bar"));
        Assert.That(bar.Attr("value").Kind, Is.EqualTo(VgUiKind.Number), "a lone {{expr}} keeps its type");
        Assert.That(bar.AttrNumber("value", 0), Is.EqualTo(101.325));
        Assert.That(bar.AttrNumber("min", -1), Is.EqualTo(0));
        Assert.That(bar.AttrNumber("max", -1), Is.EqualTo(200));
        Assert.That(bar.AttrFlag("wide"));
        Assert.That(bar.AttrFlag("absent"), Is.False);

        // Void tags need no closing tag.
        Assert.That(Render("a<br>b<divider>c"), Is.EqualTo("a<br/>b<divider/>c"));

        var toggle = VgUiTemplate.Parse("<toggle on=\"{{valveOpen}}\" enabled=\"false\"/>").Evaluate(Data(), new VgUiContext()).Single();
        Assert.That(toggle.AttrFlag("on"), Is.False);
        Assert.That(toggle.AttrFlag("enabled", true), Is.False);
        Assert.That(Render("<b visible=\"{{valveOpen}}\">hidden</b><i visible=\"{{!valveOpen}}\">shown</i>"),
            Is.EqualTo("<i visible=\"true\">shown</i>"));
    }

    [Test]
    public void IfBlocks()
    {
        const string t = "{{if pressure > 200}}high{{else if pressure > 100}}mid{{else}}low{{/if}}";
        Assert.That(Render(t), Is.EqualTo("mid"));
        Assert.That(Render("{{if valveOpen}}open{{/if}}"), Is.EqualTo(""));
        Assert.That(Render("{{if !valveOpen}}<bad>shut</bad>{{/if}}"), Is.EqualTo("<bad>shut</bad>"));
    }

    [Test]
    public void ForBlocks()
    {
        Assert.That(Render("{{for t in tanks}}{{index}}:{{t.name}} {{/for}}"), Is.EqualTo("0:Oxygen 1:air 2:Nitrogen "));
        Assert.That(Render("{{for tanks}}{{value.amount}}{{/for}}"), Is.EqualTo("312"));
        Assert.That(Render("{{for t, n in tanks}}{{n}}{{t.amount}}{{/for}}"), Is.EqualTo("031122"));
        Assert.That(Render("{{for inside in tanks}}{{inside.amount}}{{/for}}"), Is.EqualTo("312"), "a name starting with 'in'");
        Assert.That(Render("{{for t in missing}}x{{empty}}none{{/for}}"), Is.EqualTo("none"));
        Assert.That(Render("{{for t in tanks | sortby:'amount'}}{{t.amount}}{{/for}}"), Is.EqualTo("123"));
        Assert.That(Render("{{for v in holding}}{{key}}={{v}}{{/for}}"), Is.EqualTo("pressure=50"));
        // Loop variables shadow data, and are gone after the loop.
        Assert.That(Render("{{for name in tanks}}{{/for}}{{name}}"), Is.EqualTo("Canister"));
    }

    [Test]
    public void Locals()
    {
        var ctx = new VgUiContext();
        ctx.Locals["search"] = VgUiValue.Of("oxy");
        Assert.That(Render("{{for t in tanks | search:'name':local.search}}{{t.name}}{{/for}}", ctx), Is.EqualTo("Oxygen"));
        Assert.That(Render("{{local.missing ?? 'main'}}", ctx), Is.EqualTo("main"));
    }

    [Test]
    public void DefinesAndChildren()
    {
        const string t = "<define name=\"gasline\" params=\"gas amount\"><row label=\"{{gas}}\">{{amount}} mol<children/></row></define>"
                         + "<gasline gas=\"O2\" amount=\"{{tanks[0].amount}}\"><b>!</b></gasline>";
        Assert.That(Render(t), Is.EqualTo("<row label=\"O2\">3 mol<b>!</b></row>"));
    }

    [Test]
    public void Includes()
    {
        var ctx = new VgUiContext
        {
            Resolve = name => name == "part" ? VgUiTemplate.Parse("[{{name}}]") : null,
        };
        Assert.That(Render("a<include template=\"part\"/>b", ctx), Is.EqualTo("a[Canister]b"));
        Render("<include template=\"nothing\"/>", ctx);
        Assert.That(ctx.Errors, Has.Count.EqualTo(1));

        var loop = new VgUiContext();
        loop.Resolve = _ => VgUiTemplate.Parse("<include template=\"self\"/>");
        Assert.DoesNotThrow(() => Render("<include template=\"self\"/>", loop));
        Assert.That(loop.Errors, Is.Not.Empty);
    }

    [TestCase("<row>unclosed", 1)]
    [TestCase("<row>\n</section>", 2)]
    [TestCase("{{if x}}\n\nno end", 1)]
    [TestCase("{{/for}}", 1)]
    [TestCase("{{else}}", 1)]
    [TestCase("{{name", 1)]
    [TestCase("<b attr=\"never closed>", 1)]
    public void BadTemplatesThrowWithLine(string template, int line)
    {
        var ex = Assert.Throws<VgUiTemplateException>(() => VgUiTemplate.Parse(template));
        Assert.That(ex!.Line, Is.EqualTo(line), ex.Message);
    }

    [Test]
    public void MustacheWithBraces()
    {
        Assert.That(Render("{{ {'a': {'b': 7}}.a.b }}"), Is.EqualTo("7"));
        Assert.That(Render("{{ '}}' + name }}"), Is.EqualTo("}}Canister"));
    }

    [Test]
    public void DiffAndApply()
    {
        var old = Data();
        var fields = new Dictionary<string, VgUiValue>(old.Fields!)
        {
            ["pressure"] = VgUiValue.Of(99),
            ["added"] = VgUiValue.True,
        };
        fields.Remove("empty");
        var tanks = new List<VgUiValue>(old.Get("tanks").Items!);
        tanks[2] = VgUiValue.Map(new() { ["name"] = VgUiValue.Of("Plasma"), ["amount"] = VgUiValue.Of(2) });
        fields["tanks"] = VgUiValue.List(tanks);
        var current = VgUiValue.Map(fields);

        var patches = VgUiDiff.Diff(old, current);
        Assert.That(patches.Select(p => string.Join(".", p.Path)),
            Is.EquivalentTo(new[] { "pressure", "added", "empty", "tanks.2.name" }));

        var applied = VgUiDiff.Apply(old, patches);
        Assert.That(applied.DeepEquals(current), applied.ToString());
        Assert.That(old.Get("pressure").Number, Is.EqualTo(101.325), "the old tree is left alone");

        Assert.That(VgUiDiff.Diff(current, current), Is.Empty);

        var shorter = VgUiValue.Map(new Dictionary<string, VgUiValue>(current.Fields!)
        {
            ["tanks"] = VgUiValue.List(tanks.Take(1)),
        });
        var listPatch = VgUiDiff.Diff(current, shorter).Single();
        Assert.That(listPatch.Path, Is.EqualTo(new[] { "tanks" }), "a list that changes length is sent whole");
        Assert.That(VgUiDiff.Apply(current, new[] { listPatch }).DeepEquals(shorter));
    }

    /// <summary>
    /// Parses and draws (with no data) every template in <c>VG_NANO_CONVERTED</c>, the output folder of
    /// <c>Tools/_VG/vgui/convert_tmpl.py --batch</c>, so converter changes can be checked against the real parser.
    /// Skipped when the variable isn't set.
    /// </summary>
    [Test]
    public void ConvertedTemplatesParse()
    {
        var dir = System.Environment.GetEnvironmentVariable("VG_NANO_CONVERTED");
        if (string.IsNullOrEmpty(dir))
            Assert.Ignore("Set VG_NANO_CONVERTED to convert_tmpl.py's output folder.");

        ParseAll(dir);
    }

    /// <summary>Every shipped template parses and draws with no data.</summary>
    [Test]
    public void ShippedTemplatesParse()
    {
        var dir = TestContext.CurrentContext.TestDirectory;
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir, "Resources", "_VG", "VGUI")))
            dir = System.IO.Path.GetDirectoryName(dir);
        if (dir == null)
            Assert.Ignore("Resources/_VG/VGUI not found above the test folder.");
        ParseAll(System.IO.Path.Combine(dir, "Resources", "_VG", "VGUI"));
    }

    private static void ParseAll(string dir)
    {
        var failures = new List<string>();
        var files = System.IO.Directory.GetFiles(dir, "*.vgui");
        Assert.That(files, Is.Not.Empty);
        foreach (var file in files)
        {
            var name = System.IO.Path.GetFileName(file);
            try
            {
                var template = VgUiTemplate.Parse(System.IO.File.ReadAllText(file), name);
                var ctx = new VgUiContext();
                template.Evaluate(VgUiValue.Map(new Dictionary<string, VgUiValue>()), ctx);
                // With its sample data too, if it has some (samples/<name>.yml), on every screen.
                var sample = System.IO.Path.Combine(dir, "samples", System.IO.Path.ChangeExtension(name, ".yml"));
                if (System.IO.File.Exists(sample) && VgUiYaml.Parse(System.IO.File.ReadAllText(sample)) is { Kind: VgUiKind.Map } data)
                {
                    template.Evaluate(data, ctx);
                    if (data.Fields!.ContainsKey("screen"))
                    {
                        for (var screen = 0; screen < 4; screen++)
                        {
                            var fields = new Dictionary<string, VgUiValue>(data.Fields) { ["screen"] = VgUiValue.Of(screen) };
                            template.Evaluate(VgUiValue.Map(fields), ctx);
                        }
                    }
                }
                failures.AddRange(ctx.Errors.Select(e => $"{name}: {e}"));
            }
            catch (VgUiTemplateException e)
            {
                failures.Add($"{name}: {e.Message}");
            }
        }
        Assert.That(failures, Is.Empty, string.Join("\n", failures));
    }
}
