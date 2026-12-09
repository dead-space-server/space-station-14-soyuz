// Мёртвый Космос, Союз-1, Licensed under custom terms with restrictions on public hosting and commercial use, full text: https://raw.githubusercontent.com/dead-space-server/space-station-14-soyuz/master/LICENSE-SOYUZ.TXT
using Content.Server.NodeContainer.Nodes;
using Content.Server.NodeContainer;
using Content.Server.Power.Components;
using Content.Shared.DeadSpace._Soyuz.NuclearReactor;
using Content.Shared.NodeContainer;

namespace Content.Server.DeadSpace._Soyuz.MultiTilePorts;

/// <summary>
/// Создаёт и удаляет невидимые сущности-порты под большой машиной при закреплении и откреплении.
/// </summary>
public sealed class MultiTilePortsSystem : EntitySystem
{
    public const string PipeNodeName = "pipe";

    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MultiTilePortsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MultiTilePortsComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<MultiTilePortsComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnMapInit(EntityUid uid, MultiTilePortsComponent comp, MapInitEvent args)
    {
        EnsurePorts(uid, comp);
    }

    private void OnAnchorChanged(EntityUid uid, MultiTilePortsComponent comp, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored)
            EnsurePorts(uid, comp);
        else
            DeletePorts(comp);
    }

    private void OnShutdown(EntityUid uid, MultiTilePortsComponent comp, ComponentShutdown args)
    {
        DeletePorts(comp);
    }

    public void EnsurePorts(EntityUid uid, MultiTilePortsComponent? comp = null)
    {
        if (!Resolve(uid, ref comp, false))
            return;

        var xform = Transform(uid);
        if (!xform.Anchored)
            return;

        var complete = comp.Spawned.Count == comp.Ports.Count;
        if (complete)
        {
            foreach (var port in comp.Spawned.Values)
            {
                if (TerminatingOrDeleted(port))
                {
                    complete = false;
                    break;
                }
            }
        }

        if (complete)
            return;

        DeletePorts(comp);

        var rotation = xform.LocalRotation.GetCardinalDir().ToAngle();
        foreach (var spec in comp.Ports)
        {
            var coords = xform.Coordinates.Offset(rotation.RotateVec(spec.Offset));
            var port = Spawn(spec.Prototype, coords);
            var portXform = Transform(port);
            _transform.SetLocalRotation(port, rotation, portXform);
            _transform.AnchorEntity(port, portXform);
            comp.Spawned[spec.Key] = port;
        }
    }

    private void DeletePorts(MultiTilePortsComponent comp)
    {
        foreach (var port in comp.Spawned.Values)
        {
            if (!TerminatingOrDeleted(port))
                QueueDel(port);
        }

        comp.Spawned.Clear();
    }

    public PipeNode? GetPipe(EntityUid uid, string key)
    {
        if (!TryComp(uid, out MultiTilePortsComponent? comp) || !comp.Spawned.TryGetValue(key, out var port))
            return null;

        if (!TryComp(port, out NodeContainerComponent? nodes))
            return null;

        return nodes.Nodes.TryGetValue(PipeNodeName, out var node) ? node as PipeNode : null;
    }

    public PowerSupplierComponent? GetSupplier(EntityUid uid, string key)
    {
        if (!TryComp(uid, out MultiTilePortsComponent? comp) || !comp.Spawned.TryGetValue(key, out var port))
            return null;

        return TryComp(port, out PowerSupplierComponent? supplier) ? supplier : null;
    }
}
