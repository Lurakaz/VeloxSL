"""The helicopter and the van in which reinforcements come in 14.2.9. They are parts of the Surface, and an Animator moves them, on the
server as well."""
from math import prod
from zlib import crc32
from animation import BOX, GAME_OBJECT, TRANSFORM, Clip
from dump import PPtr

# WaveAnimationBase.AnimatorTrigger of these scripts, in the order of the waves.
WAVES = ("NtfWaveAnimation", "ChaosWaveAnimation", "NtfMiniWaveAnimation", "ChaosMiniWaveAnimation")
STEP = 0.04
PLAY = crc32(b"Play")


def below(transform, path=""):
    """A transform and all under it, with their paths."""
    yield transform, path
    for child in transform.m_Children:
        child = child.read()
        yield from below(child, f"{path}/{child.m_GameObject.read().m_Name}".lstrip("/"))


def plan(animator):
    """What the Animator plays from the trigger of a wave to the state it waits in: clips, and how long each. Then the clip of that
    state if it is one that ends. The transitions are left out: what they blend looks the same."""
    controller = animator.m_Controller.deref()
    tree = controller.read_typetree()
    clips = [Clip(PPtr(assetsfile=controller.assets_file, **c).deref()) for c in tree["m_AnimationClips"]]
    machine, = tree["m_Controller"]["m_StateMachineArray"]
    states = [s["data"] for s in machine["data"]["m_StateConstantArray"]]

    def clip(state):
        blend, = state["m_BlendTreeConstantArray"]
        node, = blend["data"]["m_NodeArray"]
        assert state["m_Speed"] == 1
        return clips[node["data"]["m_ClipID"]]

    def way(state):
        only, = state["m_TransitionConstantArray"]
        return only["data"]

    waits = machine["data"]["m_DefaultState"]
    first = way(states[waits])
    assert [c["data"]["m_EventID"] for c in first["m_ConditionConstantArray"]] == [PLAY] and not first["m_HasExitTime"]
    steps, at = [], first["m_DestinationState"]
    while at != waits:
        state, on = states[at], way(states[at])
        assert on["m_HasExitTime"] and not on["m_ConditionConstantArray"] and on["m_ExitTime"] <= 1
        steps.append((clip(state), clip(state).length * on["m_ExitTime"]))
        at = on["m_DestinationState"]
    last = clip(states[waits])
    return steps, None if states[waits]["m_Loop"] else (last, last.length)


def scales(t):
    """Up from a transform. None of these is stretched."""
    while t:
        x, y, z = (getattr(t.m_LocalScale, a) for a in "xyz")
        assert max(x, y, z) - min(x, y, z) < 1e-5
        yield x
        t = t.m_Father.read() if t.m_Father else None


def trip(animator):
    """The transform that moves with its colliders, how large it and its parent are, and where it is every STEP seconds."""
    steps, end = plan(animator)
    parts = list(below(animator.m_GameObject.read().m_Component[0].component.read()))
    solid = [path for t, path in parts for c in t.m_GameObject.read().m_Component
             if c.component.type.name.endswith("Collider") and c.component.read().m_Enabled]
    moved, path = next((t, path) for t, path in parts if (crc32(path.encode()), TRANSFORM, 1) in steps[0][0].bindings
                       and any(s.startswith(path) for s in solid))
    leaves = round(sum(length for _, length in steps) / STEP) if end else None
    steps += [end] if end else []
    # The colliders of the helicopter as a whole, or the front bumper of the van, which kills.
    names = {crc32(p.encode()) for _, p in parts if p.startswith(path)}
    switch, = {k for clip, _ in steps for k in clip.bindings if k[0] in names and
               k[1:] in ((GAME_OBJECT, crc32(b"m_IsActive")), (BOX, crc32(b"m_Enabled")))}
    here = crc32(path.encode())
    own, *others = scales(moved)
    outer = prod(others)
    frames, on = [], []
    for i in range(int(sum(length for _, length in steps) / STEP) + 1):
        time = i * STEP
        for clip, length in steps:
            if time <= length:
                break
            time -= length
        place = (v * outer for v in clip.get((here, TRANSFORM, 1), time))
        frames.append([round(v, 4) for v in (*place, *clip.rotation(here, time))])
        on.append(clip.get(switch, time) in (None, (1.,)))
    assert on[0]
    return moved, own, outer, dict(frames=frames, switches=[i for i in range(1, len(on)) if on[i] != on[i - 1]],
                       bumper=switch[1] == BOX, leaves=leaves)
