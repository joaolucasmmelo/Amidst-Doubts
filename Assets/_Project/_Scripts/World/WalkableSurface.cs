using UnityEngine;

// Marks a collider walked on (stairs, ramps, landings). The Bake Map wall check skips it: on slopes the
// NavMesh is an approximation that can dip a little into the surface, which isn't a wall left uncut
public class WalkableSurface : MonoBehaviour
{
}
