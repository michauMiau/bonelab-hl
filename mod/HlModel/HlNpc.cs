using System;
using System.Numerics;
using HL1MapLoader.HlModel;
using UnityEngine;
using Vector3 = UnityEngine.Vector3;

namespace HL1MapLoader.HlModel;

public enum HlNpcState
{
    Idle,
    Alert,
    Chase,
    Attack,
    Pain,
    Dead
}

/// <summary>
/// One Half-Life monster placed in the level: the studio model avatar plus the
/// kinematic body and hitboxes that make it solid ("like a rock") for the player.
/// </summary>
public sealed class HlNpc
{
    public readonly StudioFile File;
    public readonly HlAvatar Avatar;
    public readonly GameObject Root;
    public readonly string Classname;
    public readonly string TargetName;
    public readonly int Group;
    public float Health = 100f;
    public HlNpcState State = HlNpcState.Idle;
    public float StateTime;
    public float NextThink;
    public Vector3 MoveDir;
    public float MoveSpeed;

    public HlNpc(StudioFile file, HlAvatar avatar, GameObject root, string classname, string targetName, int group)
    {
        File = file;
        Avatar = avatar;
        Root = root;
        Classname = classname;
        TargetName = targetName;
        Group = group;
    }

    public Transform Transform => Root.transform;

    public bool Play(string label)
    {
        return Avatar.Play(label);
    }

    /// <summary>First label that exists in the model, in the order given.</summary>
    public bool PlayFirst(params string[] labels)
    {
        foreach (var l in labels)
            if (Avatar.Play(l))
                return true;
        return false;
    }

    public HlMonsterBrain Brain { get; set; }

    public void SetPose(int index, float frame)
    {
        Avatar.SetPose(index, frame);
    }

    /// <summary>Damage from the player. Returns true when this blow killed the NPC.</summary>
    public bool Hurt(float amount, Vector3 point, Action<string> log = null)
    {
        if (State == HlNpcState.Dead)
            return false;
        Health -= amount;
        log?.Invoke($"{Classname}[{TargetName}] hurt {amount} at {point} -> hp {Health}");
        if (Health <= 0f)
        {
            Die(log);
            return true;
        }
        if (State != HlNpcState.Pain)
        {
            State = HlNpcState.Pain;
            StateTime = 0f;
            Avatar.Play("flinch");
        }
        return false;
    }

    public void Die(Action<string> log = null)
    {
        State = HlNpcState.Dead;
        StateTime = 0f;
        log?.Invoke($"{Classname}[{TargetName}] died");
        Avatar.Play("death1");
    }

    public void Tick(float dt, Action<string> log = null)
    {
        StateTime += dt;
        Avatar.Tick(dt);
        if (State == HlNpcState.Dead && Avatar.CurrentSequence >= 0)
        {
            var seq = File.Sequences[Avatar.CurrentSequence];
            if (Avatar.Playback > seq.NumFrames + 1)
                Avatar.Tick(0f);
        }
    }
}
