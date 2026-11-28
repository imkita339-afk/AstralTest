using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        const float TipInsetX=24,TipInsetY=17,TipHeaderGap=14;
        GUIStyle tipHeading,tipCopy,tipScore,tipMetricValue,tipFine;
        Vector2 hudPointer;
        Rect tooltipSource,tooltipShell,tooltipStart;
        string tooltipTitle,tooltipText,tooltipKey,tooltipValue,lastTooltipKey;
        float tooltipSince,lastTooltipPaint;
        bool carryTooltip,paintedAttribute;
        int tooltipPaintFrame;
        string measuredMetricText,metricNote;
        float metricWidth;
        readonly List<(string Label,string Value)> tipMetrics=new List<(string,string)>();

        void BeginHudTooltip()
        {
            hudPointer=PointerInGuiScope;
            tooltipKey=null;
            if(Event.current.type==EventType.MouseMove || Event.current.type==EventType.MouseDown) keyboardItemFocus=false;
        }
        void ResetHudTooltip()
        {
            lastTooltipKey=null;
            paintedAttribute=false;
        }
        void OfferTooltip(Rect area,string key,string titleText,string copy)
        {
            if(area.Contains(PointerInGuiScope)) SetHudTooltip(area,key,titleText,copy);
        }
        void OfferAttributeTooltip(Rect area,string key,AttributeKind kind,float points,string total)
        {
            if(Event.current.type!=EventType.Repaint) return;
            tipMetrics.Clear();
            string copy=DescribeAttribute(kind,points,true,tipMetrics,out metricNote);
            SetHudTooltip(area,key,kind.ToString(),copy,total);
        }
        void SetHudTooltip(Rect localSource,string key,string titleText,string copy,string value=null,Rect? visible=null)
        {
            if(Event.current.type!=EventType.Repaint || paintingTooltip || !boardOpen || InventoryDepth<1 ||
               dragging>=0 || pointerArmed || panning || !GUI.enabled || Player.PendingReward.Value>0) return;
            // Offers can originate inside the field clip or a scrolled storage/detail row.
            var source=new Rect(hudPointer+(localSource.position-PointerInGuiScope),localSource.size);
            if(visible.HasValue)
            {
                Rect clip=visible.Value;
                source=Rect.MinMaxRect(Mathf.Max(source.xMin,clip.xMin),Mathf.Max(source.yMin,clip.yMin),
                    Mathf.Min(source.xMax,clip.xMax),Mathf.Min(source.yMax,clip.yMax));
                if(source.width<=0 || source.height<=0) return;
            }
            tooltipSource=source;
            tooltipKey=key;tooltipTitle=titleText;tooltipText=copy;tooltipValue=value;
        }
        void PrepareTooltipStyles()
        {
            int copySize=scale<.72f ? 18 : 16;
            if(tipCopy!=null && tipCopy.fontSize==copySize) return;
            measuredMetricText=null;
            tipHeading=new GUIStyle(heading){fontSize=22,wordWrap=false,padding=new RectOffset(),alignment=TextAnchor.MiddleLeft};
            tipCopy=new GUIStyle(inlineSmall){fontSize=copySize,padding=new RectOffset(),alignment=TextAnchor.MiddleLeft};
            tipCopy.normal.textColor=ink;
            tipFine=new GUIStyle(tipCopy){fontSize=copySize-1};
            tipFine.normal.textColor=muted;
            tipScore=new GUIStyle(tipCopy){fontSize=24,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleRight};
            tipMetricValue=new GUIStyle(tipCopy){alignment=TextAnchor.MiddleRight,fontStyle=FontStyle.Bold};
        }

        void MeasureTooltipMetrics(string copy)
        {
            if(measuredMetricText==copy) return;
            measuredMetricText=copy;
            float labels=0,values=0;
            foreach(var row in tipMetrics)
            {
                labels=Mathf.Max(labels,InlineFlow(row.Label,1024,tipCopy).Width);
                values=Mathf.Max(values,tipMetricValue.CalcSize(new GUIContent(row.Value)).x);
            }
            metricWidth=labels+26+values;
        }

        void DrawHudTooltip()
        {
            if(Event.current.type!=EventType.Repaint) return;
            if(!boardOpen || adminOpen || dragging>=0 || pointerArmed || panning || Player.PendingReward.Value>0)
            { ResetHudTooltip();return; }
            if(tooltipKey==null) { lastTooltipKey=null;return; }

            float now=Time.unscaledTime;
            if(lastTooltipKey!=tooltipKey)
            {
                carryTooltip=paintedAttribute && tooltipValue!=null && (Time.frameCount<=tooltipPaintFrame+1 || now-lastTooltipPaint<.14f);
                tooltipStart=tooltipShell;
                tooltipSince=now+(carryTooltip || keyboardItemFocus ? 0 : .16f);
                lastTooltipKey=tooltipKey;
            }
            if(now<tooltipSince) return;
            PrepareTooltipStyles();

            const float maxColumn=332;
            float scoreWidth=tooltipValue==null ? 0 : Mathf.Ceil(tipScore.CalcSize(new GUIContent(tooltipValue)).x)+20;
            if(tooltipValue!=null) MeasureTooltipMetrics(tooltipText);
            bool metrics=tooltipValue!=null && tipMetrics.Count>0 && metricWidth<=maxColumn;
            float copyWidth=metrics ? metricWidth : InlineFlow(tooltipText,maxColumn,tipCopy).Width;
            if(metrics && metricNote!=null) copyWidth=Mathf.Max(copyWidth,InlineFlow(metricNote,maxColumn,tipFine).Width);
            float nameWidth=InlineFlow(tooltipTitle,maxColumn-scoreWidth,tipHeading).Width;
            float column=Mathf.Ceil(Mathf.Clamp(Mathf.Max(nameWidth+scoreWidth,copyWidth),172,maxColumn));
            float headingWidth=Mathf.Max(1,column-scoreWidth);
            float headingHeight=Mathf.Max(InlineHeight(tooltipTitle,headingWidth,tipHeading),tooltipValue!=null ? 34 : 0);
            float lineHeight=Mathf.Ceil(tipCopy.fontSize*1.46f);
            float noteHeight=metrics && metricNote!=null ? InlineHeight(metricNote,column,tipFine) : 0;
            float copyHeight=metrics ? tipMetrics.Count*lineHeight+(noteHeight>0 ? 9+noteHeight : 0) : InlineHeight(tooltipText,column,tipCopy);
            var viewport=new HudLayoutGeometry.Box(12,12,width-24,height-24);
            var source=new HudLayoutGeometry.Box(tooltipSource.x,tooltipSource.y,tooltipSource.width,tooltipSource.height);
            var box=HudLayoutGeometry.Tooltip(source,column+TipInsetX*2,TipInsetY*2+headingHeight+TipHeaderGap+copyHeight,viewport);
            var target=new Rect(box.X,box.Y,box.Width,box.Height);

            float progress=Gentle ? 1 : Mathf.Clamp01((now-tooltipSince)/(carryTooltip ? .15f : .23f));
            float ease=1-Mathf.Pow(1-progress,3);
            var from=carryTooltip ? tooltipStart : TooltipBud(tooltipSource,target);
            tooltipShell=new Rect(Vector2.Lerp(from.position,target.position,ease),Vector2.Lerp(from.size,target.size,ease));
            paintedAttribute=tooltipValue!=null;lastTooltipPaint=now;tooltipPaintFrame=Time.frameCount;
            DrawOrganicSurface(tooltipShell);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            InterfaceTooltipBounds=tooltipShell;InterfaceTooltipKey=tooltipKey;InterfaceTooltipText=tooltipText;
            foreach(var run in InlineFlow(tooltipTitle,headingWidth,tipHeading).Runs)
                if(run.Attribute>=0) InterfaceTooltipTitleIcons++;
#endif
            var interior=new Rect(tooltipShell.x+TipInsetX,tooltipShell.y+TipInsetY,
                tooltipShell.width-2*TipInsetX,tooltipShell.height-2*TipInsetY);
            if(interior.width<=0 || interior.height<=0) return;
            var before=GUI.color;
            GUI.BeginClip(interior);
            paintingTooltip=true;
            try
            {
                GUI.color=before*new Color(1,1,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.14f,.7f,progress)));
                InlineText(new Rect(0,0,headingWidth,headingHeight),tooltipTitle,tipHeading);
                if(tooltipValue!=null) GUI.Label(new Rect(headingWidth,0,scoreWidth,headingHeight),tooltipValue,tipScore);
                float y=headingHeight+TipHeaderGap;
                GUI.color=before*new Color(1,1,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.35f,.96f,progress)));
                DrawPanelDivider(0,headingHeight+5,column);
                if(metrics)
                {
                    foreach(var row in tipMetrics)
                    {
                        InlineText(new Rect(0,y,column,lineHeight),row.Label,tipCopy);
                        GUI.Label(new Rect(0,y,column,lineHeight),row.Value,tipMetricValue);
                        y+=lineHeight;
                    }
                    if(noteHeight>0) InlineText(new Rect(0,y+9,column,noteHeight),metricNote,tipFine);
                }
                else InlineText(new Rect(0,y,column,copyHeight),tooltipText,tipCopy);
            }
            finally { paintingTooltip=false;GUI.EndClip();GUI.color=before; }
        }

        static Rect TooltipBud(Rect source,Rect target)
        {
            Vector2 point=source.center;
            if(target.yMin>=source.yMax) point.y=source.yMax+2;
            else if(target.yMax<=source.yMin) point.y=source.yMin-2;
            else point.x=target.center.x>=source.center.x ? source.xMax+2 : source.xMin-2;
            return new Rect(point.x-3,point.y-2,6,4);
        }
        static void DrawPanelDivider(float x,float y,float span)
            => Fill(new Rect(x,y,span,1),new Color(.62f,.52f,.8f,.30f));
    }
}
