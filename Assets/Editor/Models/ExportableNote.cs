using System.Collections.Generic;
using AssetComponents.Components.Notes;
using AssetComponents.Models;
using Editor.Common;
using UnityEngine;

namespace Editor.Models
{
    internal sealed class ExportableNote : IExportableAsset
    {
        private readonly GameObject leftNoteArrow;
        
        public ExportableNote(NoteDescriptor descriptor)
        {
            leftNoteArrow = descriptor.leftNoteArrow;
            GameObject = descriptor.gameObject;
            ObjectName = descriptor.name;
            AssetName = descriptor.noteName;
            Author = descriptor.authorName;
            AssetIcon = descriptor.icon;
        }
        
        public string TargetBeatSaberDir => "CustomNotes";
        public string FileFormat => ".note2";
        public string PrefabName => AssetBundleDefinition.NoteAssetName;

        public GameObject GameObject { get; }
        
        public string ObjectName { get; }
        public string AssetName { get; }
        public string Author { get; }
        public Texture2D AssetIcon { get; }

        public bool IsReadyForExport => leftNoteArrow;
        public IEnumerable<ValidationMessage> Validate()
        {
            yield break;
        }
    }
}
