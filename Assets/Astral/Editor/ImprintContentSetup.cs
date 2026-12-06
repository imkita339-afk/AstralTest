using System;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        internal const string ImprintSeals="Assets/Astral/Art/Weapons/Imprint/Summoner/";

        static void EnsureImprint(GameCatalog catalog)
        {
            const string path=Root+"/Weapons/imprint.asset";
            var imprint=AssetDatabase.LoadAssetAtPath<ImprintAsset>(path);
            if(!imprint)
            {
                imprint=Asset<ImprintAsset>(path);
                imprint.Form=WeaponForm.Imprint;imprint.DisplayName="Печатник";
                imprint.Description=ImprintForms.Controls(ImprintKind.Familiar);
                imprint.Damage=12;
                EditorUtility.SetDirty(imprint);
            }
            var finish=ImprintSummonArt.Atlas(ImprintSeals,"SealFinish",false);
            if(imprint.Finish!=finish) { imprint.Finish=finish; EditorUtility.SetDirty(imprint); }
            int forms=(int)ImprintKind.Packleader+1;
            if(imprint.Handles?.Length!=forms) { imprint.Handles=new ImprintHandle[forms]; EditorUtility.SetDirty(imprint); }
            for(int i=0;i<forms;i++)
            {
                var kind=(ImprintKind)i;
                var model=AssetDatabase.LoadAssetAtPath<GameObject>(ImprintSeals+kind+"Seal.fbx");
                if(!model) throw new InvalidOperationException("Missing "+kind+" hand seal.");
                var marker=model.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="LashSocket");
                Vector3 socket=model.transform.InverseTransformPoint(marker.position);
                if(socket.y>-.32f || socket.y<-.6f || Mathf.Abs(socket.z)>.17f)
                    throw new InvalidOperationException(kind+" has an invalid cord socket at "+socket.ToString("F3"));
                if(imprint.Handles[i].Model!=model || imprint.Handles[i].Socket!=socket)
                {
                    imprint.Handles[i]=new ImprintHandle{Model=model,Socket=socket};
                    EditorUtility.SetDirty(imprint);
                }
            }
            ImprintSummonArt.Bind(imprint);
            if(imprint.Description!=ImprintForms.Controls(ImprintKind.Familiar) || imprint.Range!=ImprintMotion.Reach || imprint.Interval!=ImprintMotion.Cycle)
            {
                imprint.Description=ImprintForms.Controls(ImprintKind.Familiar);imprint.Range=ImprintMotion.Reach;imprint.Interval=ImprintMotion.Cycle;
                imprint.Arc=144;imprint.BlockReduction=0;imprint.ParryWindow=0;EditorUtility.SetDirty(imprint);
            }
            if(catalog.Weapons.Any(w=>w && w.Form==WeaponForm.Imprint)) return;
            catalog.Weapons=catalog.Weapons.Append(imprint).ToArray();
            EditorUtility.SetDirty(catalog);
        }

    }

    sealed class ImprintModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if(!assetPath.StartsWith("Assets/Astral/Art/Weapons/Imprint/",StringComparison.Ordinal)) return;
            var importer=(ModelImporter)assetImporter;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.importAnimation=false;importer.importCameras=false;importer.importLights=false;
            importer.animationType=ModelImporterAnimationType.None;
        }
    }
}
