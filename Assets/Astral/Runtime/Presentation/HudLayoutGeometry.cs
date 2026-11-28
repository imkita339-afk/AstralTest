using System;

namespace Astral
{
    internal static class HudLayoutGeometry
    {
        internal readonly struct Box
        {
            public readonly float X,Y,Width,Height;
            public Box(float x,float y,float width,float height) { X=x;Y=y;Width=width;Height=height; }
        }
        internal static Box Tooltip(float anchorX,float anchorY,float width,float height,Box viewport)
            => Tooltip(new Box(anchorX,anchorY,0,0),width,height,viewport);

        internal static Box Tooltip(Box source,float width,float height,Box viewport)
        {
            width=Math.Min(width,viewport.Width);height=Math.Min(height,viewport.Height);
            const float gap=5;
            float bottom=source.Y+source.Height+gap,top=source.Y-gap-height;
            float x=source.X+(source.Width-width)*.5f,y=bottom;
            if(bottom+height>viewport.Y+viewport.Height)
            {
                if(top>=viewport.Y) y=top;
                else
                {
                    // Tall descriptions or a zoomed-in item can leave more space to the side.
                    float right=source.X+source.Width+gap;
                    x=right+width<=viewport.X+viewport.Width ? right : source.X-gap-width;
                    y=source.Y+(source.Height-height)*.5f;
                }
            }
            return new Box(Math.Max(viewport.X,Math.Min(viewport.X+viewport.Width-width,x)),
                Math.Max(viewport.Y,Math.Min(viewport.Y+viewport.Height-height,y)),width,height);
        }
    }
}
