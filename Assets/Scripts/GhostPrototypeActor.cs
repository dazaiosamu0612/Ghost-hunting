using UnityEngine;

/// <summary>Editor-authored ghost entry kept in the scene hierarchy.</summary>
public sealed class GhostPrototypeActor : MonoBehaviour
{
    public GhostHuntPrototype.GhostKind kind;
    public int index;
}
