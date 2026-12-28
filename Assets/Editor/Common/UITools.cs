using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

public static class UITools
{
    public static void Header(string text, Color? clr = null, float space = 2)
    {
        if (clr.HasValue) GUI.color = clr.Value;
        GUILayout.Label(text, EditorStyles.boldLabel);
        if (clr.HasValue) GUI.color = Color.white;
        GUILayout.Space(space);
    }

    public static void CenterHeader(string text, Color clr, float space = 2)
    {
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        GUI.color = clr;
        GUILayout.Label(text, EditorStyles.boldLabel);
        GUI.color = Color.white;
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.Space(space);
    }

    public static void ChangedToggle(ref bool isActive, string text, Action<bool> changedAction)
    {
        var newIsActive = EditorGUILayout.Toggle(text, isActive);
        if (newIsActive != isActive)
        {
            changedAction.Invoke(newIsActive);
        }

        isActive = newIsActive;
    }

    public static bool Button(string text, float height = 20, Color? color = null)
    {
        if (color.HasValue)
        {
            GUI.color = color.Value;
        }

        var pressed = GUILayout.Button(text, GUILayout.Height(height));

        GUI.color = Color.white;

        return pressed;
    }

    public static void BoldLabel(string msg, Color clr)
    {
        var oldColor = GUI.color;
        GUI.color = clr;
        GUILayout.Label(msg, EditorStyles.boldLabel);
        GUI.color = oldColor;
    }

    public static void SelectAllRenderers()
    {
        var go = Selection.activeGameObject;
        if (go)
        {
            var gos = new List<GameObject>();
            foreach (var meshRenderer in go.GetComponentsInChildren<MeshRenderer>())
            {
                gos.Add(meshRenderer.gameObject);
            }
            Selection.objects = gos.Cast<Object>().ToArray();
        }
    }
    
    public static void List(List<string> list)
    {
        var removeIdx = -1;
        
        for (var i = 0; i < list.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();

            list[i] = EditorGUILayout.TextField(list[i]);

            if (GUILayout.Button("-", GUILayout.Width(25)))
            {
                // Remove item after layout
                removeIdx = i;
            }

            EditorGUILayout.EndHorizontal();
        }

        if (removeIdx >= 0)
        {
            list.RemoveAt(removeIdx);
        }
        
        if (GUILayout.Button("+"))
        {
            list.Add(string.Empty);
        }
    }
    
    public static void AddButton(
        this VisualElement parent, string text, Action callback, 
        bool first = false, bool last = false)
    {
        var button = new Button(callback) {
            text = text,
            style = {
                height = 19,
                flexGrow = 1,
                // Remove default button spacing
                marginTop = 0,
                marginBottom = 0,
                marginLeft = 0,
                marginRight = 0,
                // Shared button appearance
                borderLeftWidth = 0,
                borderRightWidth = 0,
                borderTopWidth = 0,
                borderBottomWidth = last ? 0 : 1,
                // Rounded outer edges only
                borderTopLeftRadius = first ? 2 : 0,
                borderTopRightRadius = first ? 2 : 0,
                borderBottomLeftRadius = last ? 2 : 0,
                borderBottomRightRadius = last ? 2 : 0
            }
        };
        parent.Add(button);
    }

    public static void AddSpacer(this VisualElement parent, float height = 5f) => parent.Add(
        new() { style = { height = height, width = height } });
}
