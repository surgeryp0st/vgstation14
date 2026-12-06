using Content.Shared.StationRecords;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Client.StationRecords;

public sealed partial class GeneralRecord
{
    /// <summary>
    ///     vg13's employment record, written in character setup.
    /// </summary>
    private void AddVgNotes(GeneralStationRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.VgEmploymentNotes))
            return;

        var label = new RichTextLabel { MaxWidth = 360 };
        label.SetMessage(FormattedMessage.FromUnformatted(
            Loc.GetString("vg-record-employment", ("notes", record.VgEmploymentNotes))));
        Dna.Parent?.AddChild(label);
        label.SetPositionInParent(Dna.GetPositionInParent() + 1);
    }
}
