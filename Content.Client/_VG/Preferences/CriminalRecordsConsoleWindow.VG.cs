using Content.Shared.StationRecords;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Client.CriminalRecords;

public sealed partial class CriminalRecordsConsoleWindow
{
    private RichTextLabel? _vgNotes;

    /// <summary>
    ///     vg13's security record, written in character setup, under the person's DNA.
    /// </summary>
    private void ShowVgNotes(GeneralStationRecord record)
    {
        if (_vgNotes == null && PersonDna.Parent is { Parent: { } column } row)
        {
            _vgNotes = new RichTextLabel { MaxWidth = 360 };
            column.AddChild(_vgNotes);
            _vgNotes.SetPositionInParent(row.GetPositionInParent() + 1);
        }

        if (_vgNotes == null)
            return;

        _vgNotes.Visible = !string.IsNullOrWhiteSpace(record.VgSecurityNotes);
        _vgNotes.SetMessage(FormattedMessage.FromUnformatted(
            Loc.GetString("vg-record-security", ("notes", record.VgSecurityNotes))));
    }
}
