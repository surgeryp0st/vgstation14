using Content.Shared._VG.Genetics;

namespace Content.Server._VG.Genetics;

/// <summary>vg13 dna2_helpers.dm: the DNA modifier's pulse maths, and record transfers.</summary>
public sealed partial class VgGeneticsSystem
{
    /// <summary>BYOND <c>pick(prob(w1);a, prob(w2);b, ...)</c>: weighted, weights of 0 or less never picked.</summary>
    private int? WeightedPick(IReadOnlyList<(int Digit, float Weight)> options)
    {
        var total = 0f;
        foreach (var (_, weight) in options)
            total += MathF.Max(0, weight);

        if (total <= 0)
            return null;

        var roll = _random.NextFloat() * total;
        foreach (var (digit, weight) in options)
        {
            if (weight <= 0)
                continue;
            roll -= weight;
            if (roll < 0)
                return digit;
        }

        return options[^1].Digit;
    }

    /// <summary>
    ///     vg13 miniscramble(): a structural enzyme hex digit hit by radiation of strength rs for rd seconds.
    /// </summary>
    public int MiniScramble(int input, int rs, int rd)
    {
        float w = rs * 10, h = rs * 5;
        (int, float)[] options = input switch
        {
            >= 0xC => [(4, w), (5, w), (6, w), (7, w), (0, h + rd), (1, h + rd), (2, w - rd), (3, w - rd)],
            >= 0x4 => [(4, w), (5, w), (0xA, w), (0xB, w), (0xC, h + rd), (0xD, h + rd), (2, h + rd), (3, h + rd)],
            _ => [(8, w), (9, w), (0xA, w), (0xB, w), (0xC, w - rd), (0xD, w - rd), (0xE, h + rd), (0xF, h + rd)],
        };

        return WeightedPick(options) ?? 5;
    }

    /// <summary>
    ///     vg13 miniscrambletarget(): "bell curves around your desired target", the identity digit the console aims at.
    /// </summary>
    public int MiniScrambleTarget(int target, int rs, int rd)
    {
        float w = rs * 10;
        var options = new List<(int, float)>();
        switch (target)
        {
            case 0:
                options.AddRange([(0, w + rd), (1, w + rd), (2, w), (3, w - rd)]);
                break;
            case 1:
                options.AddRange([(0, w + rd), (1, w + rd), (2, w + rd), (3, w), (4, w - rd)]);
                break;
            case 2:
                options.AddRange([(0, w), (1, w + rd), (2, w + rd), (3, w + rd), (4, w), (5, w - rd)]);
                break;
            default:
                float[] weights = [w - rd, w, w + rd, w + rd, w + rd, w, w - rd];
                for (var i = 0; i < weights.Length; i++)
                {
                    var digit = target - 3 + i;
                    if (digit is >= 0 and <= 0xF)
                        options.Add((digit, weights[i]));
                }
                break;
        }

        return WeightedPick(options) ?? 8;
    }

    /// <summary>vg13 GetUISubBlock()/GetSESubBlock(): one of a block's three hex digits (1 is the leftmost).</summary>
    public static int GetSubBlock(int value, int subblock)
    {
        return (value >> (4 * (3 - subblock))) & 0xF;
    }

    /// <summary>vg13 SetUISubBlock()/SetSESubBlock().</summary>
    public static int SetSubBlock(int value, int subblock, int digit)
    {
        var shift = 4 * (3 - subblock);
        return (value & ~(0xF << shift)) | ((digit & 0xF) << shift);
    }

    /// <summary>A record of someone's DNA (vg13 dna.Clone() into a /datum/dna2/record).</summary>
    public VgDnaRecord Record(VgDnaComponent dna, VgDnaBuffer types, string name)
    {
        return new VgDnaRecord
        {
            Types = types,
            Name = name,
            UI = new List<int>(dna.UI),
            SE = new List<int>(dna.SE),
            UniqueEnzymes = dna.UniqueEnzymes,
            RealName = dna.RealName,
            Species = dna.Species,
        };
    }

    /// <summary>
    ///     vg13 dnainjector inject() and the console's buffer transfer: a record's identity (and name), or its
    ///     structural enzymes, written onto a mob. <paramref name="block"/> 0 writes all of it.
    /// </summary>
    public void ApplyRecord(Entity<VgDnaComponent> ent, VgDnaRecord record, int block = 0, bool forced = false)
    {
        if ((record.Types & VgDnaBuffer.UI) != 0)
        {
            if (block == 0)
            {
                if (record.UI.Count == VgDna.UiLength)
                    ent.Comp.UI = new List<int>(record.UI);

                if ((record.Types & VgDnaBuffer.UE) != 0 && record.RealName.Length > 0)
                {
                    SetRealName(ent, record.RealName);
                    _meta.SetEntityName(ent, record.RealName);
                }
            }
            else if (block <= record.UI.Count)
            {
                SetUIValue(ent, block, record.UI[block - 1]);
            }

            Dirty(ent);
            UpdateAppearance(ent);
        }
        else if ((record.Types & VgDnaBuffer.SE) != 0)
        {
            if (block == 0)
            {
                if (record.SE.Count == VgDna.SeLength)
                    ent.Comp.SE = new List<int>(record.SE);
            }
            else if (block <= record.SE.Count)
            {
                SetSEValue(ent, block, record.SE[block - 1]);
            }

            Dirty(ent);
            DomutCheck(ent, forced);
        }
    }
}
