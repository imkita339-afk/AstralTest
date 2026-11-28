using System;

namespace Astral.Core
{
    // Field motion integrates a spring toward the grabbed point. A stored item can
    // follow the same target directly until it enters the field.
    public sealed class GuidedDrag
    {
        public float X { get; private set; }
        public float Y { get; private set; }
        public float VelocityX { get; private set; }
        public float VelocityY { get; private set; }
        public float TargetX => targetX;
        public float TargetY => targetY;
        public bool Released { get; private set; }
        public bool Settled => Released && VelocityX*VelocityX+VelocityY*VelocityY<16;
        float offsetX,offsetY,targetX,targetY;
        float speedLimit;
        readonly bool heavy;
        public GuidedDrag(float x,float y,float pointerX,float pointerY,bool heavy=false,float maxSpeed=0)
        {
            X=x;Y=y;offsetX=pointerX-x;offsetY=pointerY-y;targetX=x;targetY=y;this.heavy=heavy;
            speedLimit=maxSpeed>0 && float.IsFinite(maxSpeed) ? maxSpeed : heavy ? 850 : 1300;
        }
        public void Guide(float pointerX,float pointerY,bool immediate=false)
        {
            if(Released || !float.IsFinite(pointerX) || !float.IsFinite(pointerY)) return;
            targetX=pointerX-offsetX;targetY=pointerY-offsetY;
            if(immediate)
            {
                X=targetX;Y=targetY;VelocityX=VelocityY=0;
                return;
            }
            // A pointer reversal is an active brake. Do not carry an old cursor spike
            // toward the edge after the user has already moved back inside.
            if((targetX-X)*VelocityX<=0) VelocityX*=.08f;
            if((targetY-Y)*VelocityY<=0) VelocityY*=.08f;
        }
        public void Release() { Released=true; }
        public void ReleaseWithin(float x,float y,float maxDrift,float minX,float maxX,float minY,float maxY)
        {
            X=targetX=x;Y=targetY=y;
            float speed=(float)Math.Sqrt(VelocityX*VelocityX+VelocityY*VelocityY);
            float limit=Math.Max(0,maxDrift)*14;
            if(speed>limit && speed>0) { VelocityX*=limit/speed;VelocityY*=limit/speed; }
            // Integrated exponential drift is velocity / 14. It may use the available
            // interior space, but released inertia supplies no extra edge pressure.
            VelocityX=Math.Max(Math.Min(VelocityX,Math.Max(0,maxX-x)*14),-Math.Max(0,x-minX)*14);
            VelocityY=Math.Max(Math.Min(VelocityY,Math.Max(0,maxY-y)*14),-Math.Max(0,y-minY)*14);
            Released=true;
        }
        public void Transform(float scale,float translateX,float translateY)
        {
            if(!float.IsFinite(scale) || scale<=0 || !float.IsFinite(translateX) || !float.IsFinite(translateY)) return;
            X=X*scale+translateX;Y=Y*scale+translateY;
            targetX=targetX*scale+translateX;targetY=targetY*scale+translateY;
            offsetX*=scale;offsetY*=scale;VelocityX*=scale;VelocityY*=scale;
            speedLimit*=scale;
        }
        public void Tick(float dt)
        {
            if(!float.IsFinite(dt) || dt<=0) return;
            int count=Math.Max(1,(int)Math.Ceiling(Math.Min(dt,.1f)*120));dt=Math.Min(dt,.1f)/count;
            for(int step=0;step<count;step++)
            {
                float vx=VelocityX,vy=VelocityY;
                if(Released)
                {
                    float fade=(float)Math.Exp(-14*dt);
                    X+=vx*(1-fade)/14;Y+=vy*(1-fade)/14;VelocityX=vx*fade;VelocityY=vy*fade;continue;
                }
                float omega=heavy ? 10 : 16,decay=(float)Math.Exp(-omega*dt);
                float dx=X-targetX,dy=Y-targetY,tx=(vx+omega*dx)*dt,ty=(vy+omega*dy)*dt;
                float nextX=targetX+(dx+tx)*decay,nextY=targetY+(dy+ty)*decay;
                vx=(vx-omega*tx)*decay;vy=(vy-omega*ty)*decay;
                float moveX=nextX-X,moveY=nextY-Y,distance=(float)Math.Sqrt(moveX*moveX+moveY*moveY),limit=speedLimit*dt;
                if(distance>limit) { moveX*=limit/distance;moveY*=limit/distance;vx=moveX/dt;vy=moveY/dt; }
                X+=moveX;Y+=moveY;VelocityX=vx;VelocityY=vy;
            }
        }
    }
}
