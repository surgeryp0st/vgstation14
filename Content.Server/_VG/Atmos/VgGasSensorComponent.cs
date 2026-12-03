namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13 metrics_monitored on an air sensor or meter: what it reports to the air control consoles (pressure,
///     temperature, and the percentage of any of oxygen, nitrogen, carbon_dioxide, plasma, sleeping_agent). A meter
///     reports its pipe's air; anything else its tile's. Its id_tag is a <c>VgIdTag</c>.
/// </summary>
[RegisterComponent]
public sealed partial class VgGasSensorComponent : Component
{
    [DataField]
    public List<string> Metrics = new() { "pressure", "temperature" };
}
