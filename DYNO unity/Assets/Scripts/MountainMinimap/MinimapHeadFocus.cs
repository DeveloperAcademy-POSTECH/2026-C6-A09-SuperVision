using UnityEngine;
namespace SuperVision.MountainMinimap {
    // Head direction, not eye tracking. All timers use unscaled time supplied by the caller.
    public sealed class MinimapHeadFocus {
        public bool Active { get; private set; }
        public float Alpha { get; private set; }
        float entered, departed;
        public void Reset() { Active=false; Alpha=0; entered=departed=0; }
        public void Step(bool tracked, bool inside, float deltaTime) {
            if (!tracked) { Reset(); return; }
            float dt=Mathf.Clamp(deltaTime,0,.1f);
            if (inside) { departed=0; entered+=dt; if(entered>=.3f) Active=true; }
            else { entered=0; departed+=dt; if(departed>=.5f) Active=false; }
            Alpha=Mathf.MoveTowards(Alpha,Active?1:0,dt/.2f);
        }
        public static bool Contains(Ray localHeadRay, Bounds bounds, float angularMargin=0) {
            if(bounds.IntersectRay(localHeadRay,out float distance) && distance>=0)return true;
            if(angularMargin<=0 || localHeadRay.direction.sqrMagnitude<.0001f)return false;
            var direction=localHeadRay.direction.normalized;
            float along=Vector3.Dot(bounds.center-localHeadRay.origin,direction);
            if(along<=0)return false;
            // Permit looking near the visible target. Angular tolerance stays consistent with distance.
            var nearest=bounds.ClosestPoint(localHeadRay.origin+direction*along);
            return Vector3.Angle(direction,nearest-localHeadRay.origin)<=angularMargin;
        }
    }
}
