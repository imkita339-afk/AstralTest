using System;
using System.Collections.Generic;

namespace Astral
{
    // A small IMGUI text-flow model. It has no native engine dependency so wrap,
    // baseline and unbroken/localized text can be checked independently of Unity.
    internal static class HudInlineLayout
    {
        internal readonly struct Run
        {
            public readonly string Text;
            public readonly int Attribute;
            public readonly float X, Y, Width;
            public Run(string text, int attribute, float x, float y, float width)
            { Text=text; Attribute=attribute; X=x; Y=y; Width=width; }
        }
        internal sealed class Flow
        {
            public readonly List<Run> Runs = new List<Run>();
            public float Width,Height;
        }
        static readonly string[] Names = { "Gravis", "Lux", "Reson", "Totum" };

        internal static Flow Layout(string text, float width, float lineHeight, float iconWidth, Func<string,float> measure)
        {
            var flow=new Flow();
            if(string.IsNullOrEmpty(text)) return flow;
            width=Math.Max(1,width); float x=0,y=0,space=measure(" "); bool pendingSpace=false;
            for(int at=0;at<text.Length;)
            {
                if(text[at]=='\r') { at++;continue; }
                if(text[at]=='\n') { x=0;y+=lineHeight;pendingSpace=false;at++;continue; }
                if(char.IsWhiteSpace(text[at])) { pendingSpace=x>0;at++;continue; }
                int end=at;
                while(end<text.Length && !char.IsWhiteSpace(text[end])) end++;
                string word=text.Substring(at,end-at); at=end;
                var pieces=new List<(string Text,int Attribute)>();int plainAt=0;
                for(int c=0;c<word.Length;c++)
                {
                    // {Gravis}: the attribute's icon alone, without its name.
                    if(word[c]=='{')
                    {
                        int close=word.IndexOf('}',c+1);
                        int iconKind=close>c ? Array.IndexOf(Names,word.Substring(c+1,close-c-1)) : -1;
                        if(iconKind>=0)
                        {
                            if(c>plainAt) pieces.Add((word.Substring(plainAt,c-plainAt),-1));
                            pieces.Add(("",iconKind));plainAt=close+1;c=close;continue;
                        }
                    }
                    for(int kind=0;kind<Names.Length;kind++)
                    {
                        string name=Names[kind];int after=c+name.Length;
                        if(after>word.Length || string.CompareOrdinal(word,c,name,0,name.Length)!=0 ||
                            c>0 && (char.IsLetterOrDigit(word[c-1]) || word[c-1]=='_') ||
                            after<word.Length && (char.IsLetterOrDigit(word[after]) || word[after]=='_')) continue;
                        if(c>plainAt) pieces.Add((word.Substring(plainAt,c-plainAt),-1));
                        pieces.Add((name,kind));plainAt=after;c=after-1;break;
                    }
                }
                if(plainAt<word.Length) pieces.Add((word.Substring(plainAt),-1));
                float wordWidth=0;
                foreach(var piece in pieces) wordWidth+=measure(piece.Text)+(piece.Attribute>=0 ? iconWidth : 0);
                if(x>0 && x+(pendingSpace ? space : 0)+wordWidth>width) { x=0;y+=lineHeight;pendingSpace=false; }
                if(pendingSpace && x>0) x+=space;
                pendingSpace=false;
                foreach(var piece in pieces)
                {
                    float pieceWidth=measure(piece.Text)+(piece.Attribute>=0 ? iconWidth : 0);
                    if(wordWidth<=width || pieceWidth<=width)
                    {
                        if(x>0 && x+pieceWidth>width) { x=0;y+=lineHeight; }
                        flow.Runs.Add(new Run(piece.Text,piece.Attribute,x,y,pieceWidth));x+=pieceWidth;
                        continue;
                    }
                    // Long identifiers/localized text never escape the content
                    // column. Preserve UTF-16 surrogate pairs while splitting.
                    for(int c=0;c<piece.Text.Length;)
                    {
                        int length=char.IsHighSurrogate(piece.Text[c]) && c+1<piece.Text.Length && char.IsLowSurrogate(piece.Text[c+1]) ? 2 : 1;
                        string glyph=piece.Text.Substring(c,length);float glyphWidth=measure(glyph);c+=length;
                        if(x>0 && x+glyphWidth>width) { x=0;y+=lineHeight; }
                        flow.Runs.Add(new Run(glyph,-1,x,y,glyphWidth));x+=glyphWidth;
                    }
                }
            }
            foreach(var run in flow.Runs) flow.Width=Math.Max(flow.Width,run.X+run.Width);
            flow.Height=y+lineHeight;
            return flow;
        }
    }
}
