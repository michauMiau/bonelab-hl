using System;
using UnityEngine;

namespace HL1MapLoader.HlModel;

/// <summary>MONSTERSTATE from dlls/monsters.h. HUNT is the chase state.</summary>
public enum HlState
{
    None,
    Idle,
    Alert,
    Combat,
    Hunt,
    Dead,
    Script
}

/// <summary>bits_COND_* condition flags, same bit values as dlls/monsters.h.</summary>
[Flags]
public enum HlCond
{
    None = 0,
    NewEnemy = 1,
    SeeEnemy = 2,
    HearSound = 4,
    LightDamage = 8,
    HeavyDamage = 16,
    Provoked = 32,
    LostEnemy = 64
}

/// <summary>Which Half-Life behaviour set an NPC runs.</summary>
public enum HlMonsterKind
{
    Scientist,
    Barney,
    Zombie,
    Headcrab,
    Houndeye,
    Hgrunt,
    Controller,
    Generic
}

/// <summary>
/// Half-Life monster brain: the GetIdealState/RunAI state machine from
/// dlls/monsterstate.cpp plus the per-species bits from scientist.cpp,
/// barney.cpp and zombie.cpp. Senses are distance/FOV/raycast based; the
/// enemy is the Bonelab player.
/// </summary>
public sealed class HlMonsterBrain
{
    public readonly HlNpc Npc;
    public HlMonsterKind Kind;
    public HlState State = HlState.Idle;
    public HlCond Conditions;

    public Vector3 LastKnownEnemy;
    public float IdealYaw;
    public float NextThink;
    public float AttackCooldown;
    public float StateTime;
    public float HitAt = -1f;
    public float DamageAt;
    public bool HasEnemy;
    public float AlertTime;

    /// <summary>Raised when this monster lands a hit on the player.</summary>
    public Action<float, Vector3> PlayerHurt;

    // senses
    public float ViewDistance = 55f;
    public float FieldOfView = 180f;
    public float HearDistance = 18f;
    public float AttackRange = 0.9f;
    public float AttackDamage = 8f;
    public float AttackDelay = 0.45f;
    public bool CanAttack = true;
    public float MoveSpeed = 1.1f;
    public float TurnSpeed = 220f;

    public bool Ranged;
    bool _reported;
    public HL1MapLoader.Bsp.NodeGraph Graph;
    public Transform PlayerRoot;
    System.Collections.Generic.List<Vector3> Path;
    int PathIndex;

    // scripted_sequence: walk to the marker, play the entry, then hold the idle
    public string ScriptEntry = "";
    public string ScriptIdle = "";
    public string ScriptMove = "";
    public Vector3 ScriptOrigin;
    public bool InScript;
    int ScriptPhase;
    bool ScriptRestored;
    HlState ScriptPrevState;

    public HlMonsterBrain(HlNpc npc, HlMonsterKind kind)
    {
        Npc = npc;
        Kind = kind;
        if (kind == HlMonsterKind.Hgrunt || kind == HlMonsterKind.Barney)
        {
            Ranged = true;
            AttackRange = 12f;
            AttackDamage = kind == HlMonsterKind.Hgrunt ? 4f : 5f;
            MoveSpeed = 1.4f;
        }
        else if (kind == HlMonsterKind.Headcrab)
        {
            AttackRange = 0.8f;
            AttackDamage = 6f;
            MoveSpeed = 1.8f;
        }
        else if (kind == HlMonsterKind.Scientist)
            CanAttack = false;
    }

    public static HlMonsterKind KindFor(string classname, string model)
    {
        var k = classname != null && classname.StartsWith("monster_", StringComparison.Ordinal)
            ? classname.Substring("monster_".Length)
            : model ?? "";
        return k switch
        {
            "scientist" or "scientist_dead" => HlMonsterKind.Scientist,
            "barney" or "barney_dead" or "male_assassin" => HlMonsterKind.Barney,
            "zombie" => HlMonsterKind.Zombie,
            "headcrab" => HlMonsterKind.Headcrab,
            "houndeye" => HlMonsterKind.Houndeye,
            "human_grunt" or "hgrunt" => HlMonsterKind.Hgrunt,
            "controller" or "alien_grunt" or "alien_slave" => HlMonsterKind.Controller,
            _ => HlMonsterKind.Generic
        };
    }

    public void MakeProvoked(Vector3 from)
    {
        Conditions |= HlCond.Provoked | HlCond.LightDamage;
        LastKnownEnemy = from;
        if (State == HlState.Idle || State == HlState.Alert)
            State = HlState.Alert;
        AlertTime = 8f;
    }

    /// <summary>Port of CBaseMonster::GetIdealState().</summary>
    HlState GetIdealState()
    {
        var c = Conditions;
        switch (State)
        {
            case HlState.Idle:
                if (c.HasFlag(HlCond.NewEnemy))
                    return HlState.Combat;
                if (c.HasFlag(HlCond.LightDamage))
                {
                    IdealYaw = YawToward(LastKnownEnemy);
                    return HlState.Alert;
                }
                if (c.HasFlag(HlCond.HeavyDamage))
                {
                    IdealYaw = YawToward(LastKnownEnemy);
                    return HlState.Alert;
                }
                if (c.HasFlag(HlCond.HearSound))
                {
                    IdealYaw = YawToward(LastKnownEnemy);
                    return HlState.Alert;
                }
                break;
            case HlState.Alert:
                if (c.HasFlag(HlCond.NewEnemy | HlCond.SeeEnemy))
                    return HlState.Combat;
                if (c.HasFlag(HlCond.HearSound))
                    IdealYaw = YawToward(LastKnownEnemy);
                break;
            case HlState.Combat:
                if (!HasEnemy)
                    return HlState.Alert;
                break;
            case HlState.Hunt:
                break;
            case HlState.Dead:
                return HlState.Dead;
        }
        return State;
    }

    float YawToward(Vector3 target)
    {
        var d = target - Npc.Transform.position;
        return d.sqrMagnitude < 0.0001f ? IdealYaw : Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    }

    /// <summary>Port of CBaseMonster::Look(): distance, view cone, then raycast.</summary>
    bool CanSee(Vector3 target, float eyeHeight)
    {
        var eye = Npc.Transform.position + Vector3.up * eyeHeight;
        var to = target - eye;
        var dist = to.magnitude;
        if (dist > ViewDistance)
            return false;
        var fwd = Npc.Transform.forward;
        var cos = Mathf.Cos(FieldOfView * 0.5f * Mathf.Deg2Rad);
        if (dist > 1.5f && Vector3.Dot(fwd.normalized, to.normalized) < cos)
            return false;
        return HasLineOfSight(eye, target);
    }

    /// <summary>Raycast that ignores this monster's own hitboxes and the player's body.</summary>
    bool HasLineOfSight(Vector3 from, Vector3 to)
    {
        var dir = to - from;
        var dist = dir.magnitude;
        if (dist < 0.001f)
            return true;
        dir /= dist;
        for (var guard = 0; guard < 8; guard++)
        {
            if (!Physics.Raycast(from, dir, out var hit, dist, ~0, QueryTriggerInteraction.Ignore))
                return true;
            if (!Owned(hit.collider))
                return false;
            from = hit.point + dir * 0.02f;
            dist -= hit.distance + 0.02f;
            if (dist <= 0f)
                return true;
        }
        return true;
    }

    bool Owned(Collider c)
    {
        var t = c.transform;
        return t.IsChildOf(Npc.Root.transform)
            || PlayerRoot is not null && t.IsChildOf(PlayerRoot);
    }

    public void Tick(float dt, Vector3 player, float eyeHeight, Action<string> log)
    {
        if (Npc.State == HlNpcState.Dead)
            return;

        if (NextThink <= 0f)
        {
            NextThink = 0.1f;
            Think(player, eyeHeight, log);
        }
        NextThink -= dt;

        Run(dt, player, log);
    }

    void Think(Vector3 player, float eyeHeight, Action<string> log)
    {
        var seen = CanSee(player, eyeHeight);
        if (!_reported)
        {
            _reported = true;
            log?.Invoke($"{Npc.Classname}[{Npc.TargetName}] brain online, player {player}, dist {(player - Npc.Transform.position).magnitude:F1}, sees {seen}");
        }
        if (seen)
        {
            if (!HasEnemy)
            {
                Conditions |= HlCond.NewEnemy;
                log?.Invoke($"{Npc.Classname}[{Npc.TargetName}] sees the player at {player}");
            }
            HasEnemy = true;
            LastKnownEnemy = player;
            Conditions |= HlCond.SeeEnemy;
        }
        else if (HasEnemy)
        {
            // out of sight: keep fighting toward the last known position for a
            // while (HL1 keeps thinking in COMBAT outside the PVS)
            if ((LastKnownEnemy - Npc.Transform.position).sqrMagnitude < 2f)
            {
                HasEnemy = false;
                Conditions |= HlCond.LostEnemy;
            }
        }

        if (AlertTime > 0f)
            AlertTime -= 0.1f;
        else if (State == HlState.Alert && !HasEnemy)
            State = HlState.Idle;

        var ideal = GetIdealState();
        if (ideal != State)
        {
            var prev = State;
            State = ideal;
            StateTime = 0f;
            log?.Invoke($"{Npc.Classname}[{Npc.TargetName}] state {prev} -> {ideal} (enemy {(HasEnemy ? "yes" : "no")})");
            OnEnterState(log);
        }
        Conditions &= ~(HlCond.LightDamage | HlCond.HeavyDamage);
    }

    void OnEnterState(Action<string> log)
    {
        switch (State)
        {
            case HlState.Idle:
                Npc.PlayFirst("idle1", "idle");
                break;
            case HlState.Alert:
                Npc.PlayFirst("idle1", "idle");
                break;
            case HlState.Hunt:
            case HlState.Combat:
                if (Kind == HlMonsterKind.Scientist)
                    Npc.PlayFirst("flee", "run", "walk");
                else
                    Npc.PlayFirst("run", "walk");
                break;
        }
    }

    /// <summary>
    /// Start a scripted_sequence: walk to the marker, play the entry sequence,
    /// then hold the idle sequence. Mirrors dlls/scripted.cpp (SCRIPT_WalkTo /
    /// SCRIPT_Play / SCRIPT_WaitForFinish / SCRIPT_Idle).
    /// </summary>
    public void StartScript(string entry, string idle, string move, Vector3 origin, Action<string> log)
    {
        ScriptEntry = entry ?? "";
        ScriptIdle = idle ?? "";
        ScriptMove = move ?? "";
        ScriptOrigin = origin;
        InScript = true;
        ScriptPhase = 0;
        ScriptRestored = false;
        ScriptPrevState = State;
        Path = null;
        log?.Invoke($"{Npc.Classname}[{Npc.TargetName}] scripted: walk to {origin}, entry '{ScriptEntry}', idle '{ScriptIdle}'");
    }

    public void StopScript(Action<string> log)
    {
        if (!InScript)
            return;
        InScript = false;
        Path = null;
        State = HlState.Idle;
        log?.Invoke($"{Npc.Classname}[{Npc.TargetName}] scripted: done, back to idle");
    }

    void RunScript(float dt, Action<string> log)
    {
        var pos = Npc.Transform.position;
        var to = ScriptOrigin - pos;
        to.y = 0f;
        var dist = to.magnitude;
        var yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;

        switch (ScriptPhase)
        {
            case 0: // walk to the marker
                if (dist > 0.45f)
                {
                    Turn(yaw, dt);
                    if (!StepAlongPath(dt, ScriptOrigin))
                        Move(to.normalized, dt);
                    if (ScriptMove.Length > 0 && Npc.Avatar.CurrentSequenceLabel != ScriptMove)
                        Npc.Play(ScriptMove);
                }
                else
                {
                    ScriptPhase = 1;
                    Path = null;
                    Npc.SetPose(0, 0f);
                }
                break;
            case 1: // play the entry sequence through to its last frame
                if (ScriptEntry.Length > 0)
                {
                    Npc.Play(ScriptEntry);
                    if (Npc.Avatar.Playback >= Npc.Avatar.SequenceFrames - 1)
                        ScriptPhase = 2;
                }
                else
                    ScriptPhase = 2;
                break;
            case 2: // hold the idle sequence
                if (ScriptIdle.Length > 0 && Npc.Avatar.CurrentSequenceLabel != ScriptIdle)
                    Npc.Play(ScriptIdle);
                break;
        }
    }

    void Run(float dt, Vector3 player, Action<string> log)
    {
        if (InScript)
        {
            RunScript(dt, log);
            return;
        }
        StateTime += dt;
        if (AttackCooldown > 0f)
            AttackCooldown -= dt;
        if (HitAt > 0f)
        {
            HitAt -= dt;
            if (HitAt <= 0f)
                LandHit(player, log);
        }

        var pos = Npc.Transform.position;
        var target = HasEnemy ? player : LastKnownEnemy;
        var to = target - pos;
        to.y = 0f;
        var dist = to.magnitude;
        var yaw = YawToward(target);
        var arrived = dist < 0.35f;

        switch (State)
        {
            case HlState.Idle:
                break;
            case HlState.Alert:
                Turn(yaw, dt);
                break;
            case HlState.Hunt:
            case HlState.Combat:
                Turn(yaw, dt);
                var stop = Ranged ? AttackRange * 0.75f : AttackRange * 0.6f;
                if (!arrived && dist > stop)
                {
                    if (Kind == HlMonsterKind.Scientist)
                        MoveBackward(dt);
                    else if (!StepAlongPath(dt, target))
                        MoveForward(dt);
                }
                else if (Kind == HlMonsterKind.Scientist)
                    MoveBackward(dt);
                if (CanAttack && AttackCooldown <= 0f && dist <= AttackRange && Mathf.Abs(AngleDelta(yaw)) < 35f)
                    StartAttack(log);
                break;
            case HlState.Dead:
                break;
        }
    }

    void StartAttack(Action<string> log)
    {
        AttackCooldown = Ranged ? 1.2f : 0.9f;
        HitAt = AttackDelay;
        var seq = Ranged ? "attack1" : Kind == HlMonsterKind.Headcrab ? "jumpattack" : "attack1";
        if (!Npc.PlayFirst(seq, "attack", "melee", "claw"))
            log?.Invoke($"{Npc.Classname}: no attack sequence '{seq}'");
    }

    void LandHit(Vector3 player, Action<string> log)
    {
        var dist = (player - Npc.Transform.position).magnitude;
        if (dist > AttackRange * 1.35f)
            return;
        if (Ranged && !HasLineOfSight(Npc.Transform.position + Vector3.up, player))
            return;
        log?.Invoke($"{Npc.Classname}[{Npc.TargetName}] hits player for {AttackDamage}");
        PlayerHurt?.Invoke(AttackDamage, player);
    }

    /// <summary>Follow the node-graph path when the straight line is blocked.</summary>
    bool StepAlongPath(float dt, Vector3 target)
    {
        if (Graph is null || Graph.Empty)
            return false;
        var direct = !HasLineOfSight(Npc.Transform.position + Vector3.up * 0.5f, target);
        if (direct)
        {
            Path = null;
            return false;
        }
        if (Path is null || PathIndex >= Path.Count)
        {
            Path = Graph.FindPath(Npc.Transform.position, target);
            PathIndex = 0;
            if (Path.Count == 0)
                return false;
        }
        var node = Path[PathIndex];
        var to = node - Npc.Transform.position;
        to.y = 0f;
        if (to.magnitude < 0.5f)
        {
            PathIndex++;
            if (PathIndex >= Path.Count)
            {
                Path = null;
                return false;
            }
            node = Path[PathIndex];
            to = node - Npc.Transform.position;
            to.y = 0f;
        }
        var yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        Turn(yaw, dt);
        Move(to.normalized, dt);
        return true;
    }

    void Turn(float yaw, float dt)
    {
        var cur = Npc.Transform.eulerAngles.y;
        var delta = Mathf.DeltaAngle(cur, yaw);
        var step = Mathf.Clamp(delta, -TurnSpeed * dt, TurnSpeed * dt);
        Npc.Transform.rotation = Quaternion.Euler(0f, cur + step, 0f);
    }

    float AngleDelta(float yaw) => Mathf.DeltaAngle(Npc.Transform.eulerAngles.y, yaw);

    void MoveForward(float dt)
    {
        var dir = Npc.Transform.forward;
        Move(dir, dt);
    }

    void MoveBackward(float dt)
    {
        var dir = -Npc.Transform.forward;
        Move(dir, dt);
    }

    void Move(Vector3 dir, float dt)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
            return;
        dir.Normalize();
        var rb = Npc.Root.GetComponent<Rigidbody>();
        if (rb is null)
            return;
        // whiskers: slide along whatever the monster walks into instead of
        // pushing through the level
        var origin = rb.position + Vector3.up * 0.5f;
        if (WhiskerBlocked(origin, dir, 0.75f, out var hit))
        {
            var right = Quaternion.Euler(0f, 45f, 0f) * dir;
            var left = Quaternion.Euler(0f, -45f, 0f) * dir;
            dir = !WhiskerBlocked(origin, right, 0.9f, out _) ? right : left;
        }
        var step = dir * (MoveSpeed * dt);
        rb.MovePosition(rb.position + step);
    }

    bool WhiskerBlocked(Vector3 origin, Vector3 dir, float dist, out RaycastHit hit) =>
        Physics.Raycast(origin, dir, out hit, dist, ~0, QueryTriggerInteraction.Ignore)
        && !Owned(hit.collider);
}
