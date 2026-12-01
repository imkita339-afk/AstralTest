using UnityEngine;

namespace Astral
{
    // The inventory is closed while a fight is on: Tab and the corner button are refused with a
    // visible and audible cue, and an open inventory folds away when a fight begins.
    public sealed partial class AstralHUD
    {
        float inventoryDeniedAt=-10;
        RunPhase lastSeenPhase=RunPhase.Arrival;

        bool InventoryLockedByCombat => Player && RunDirector.Instance && RunDirector.Instance.IsSpawned &&
            RunDirector.Instance.Phase.Value==RunPhase.Combat && Player.PendingReward.Value==0;

        // Player-initiated toggle (Tab, corner button). Closing is always allowed.
        void RequestBoardToggle()
        {
            if(!boardOpen && InventoryLockedByCombat) { DenyInventory();return; }
            SetBoardOpen(!boardOpen);
        }
        void DenyInventory()
        {
            if(Time.unscaledTime-inventoryDeniedAt>.35f && Player)
                GameplayAudio.Play(GameSound.Miss,Player.NetworkObjectId,Player.transform.position,true);
            inventoryDeniedAt=Time.unscaledTime;
        }
        void TickCombatInventoryLock()
        {
            var run=RunDirector.Instance;
            if(!Player || !run || !run.IsSpawned) { lastSeenPhase=RunPhase.Arrival;return; }
            var phase=run.Phase.Value;
            if(phase==RunPhase.Combat && lastSeenPhase!=RunPhase.Combat && (boardOpen || InventoryDepth>0) && InventoryLockedByCombat)
            { SetBoardOpen(false);inventoryDeniedAt=Time.unscaledTime; }
            lastSeenPhase=phase;
        }
        string InventoryHint => boardOpen ? "Tab · закрыть" : InventoryLockedByCombat ? "В бою · закрыт" : "Tab · поле    Alt · курсор";

        void DrawInventoryDenied()
        {
            if(!Player) return;
            float age=Time.unscaledTime-inventoryDeniedAt;
            bool combat=InventoryLockedByCombat;
            if(combat && !boardOpen)
            {
                // A lock mark over the inventory corner for the whole fight.
                var lockCenter=new Vector2(110,50);
                float shake=age<.4f && !Gentle ? Mathf.Sin(age*60)*(1-age/.4f)*5 : 0;
                lockCenter.x+=shake;
                HaloAt(lockCenter,46,new Color(1,.35f,.4f,.35f+(age<1 ? .4f*(1-age) : 0)));
                Fill(new Rect(lockCenter.x-7,lockCenter.y-2,14,10),new Color(1,.55f,.58f,.95f));
                CircleLine(lockCenter+new Vector2(0,-4),5,new Color(1,.55f,.58f,.95f),1.5f);
            }
            if(age>1.8f) return;
            float alpha=age<.15f ? age/.15f : age>1.3f ? 1-(age-1.3f)/.5f : 1;
            var before=GUI.color;GUI.color=before*new Color(1,1,1,alpha);
            var rect=new Rect(width*.5f-230,height*.22f,460,44);
            Fill(rect,new Color(.06f,.015f,.03f,.88f));
            Fill(new Rect(rect.x,rect.yMax-2,rect.width,2),new Color(1,.4f,.45f,.9f));
            LabelShadow(new Rect(rect.x,rect.y+8,rect.width,28),"Инвентарь недоступен в бою",centered);
            GUI.color=before;
        }
    }
}
