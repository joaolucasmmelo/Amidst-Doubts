using UnityEngine;

// Interface for objects enemies can bash (doors). Kept apart from IDamageable so player shots don't affect them
public interface IBashable
{
    // Only one basher at a time. Returns false if someone else is already bashing
    bool TryStartBashing(Object basher);
    void StopBashing(Object basher);
    void Bash(Object basher, float damage);
}
