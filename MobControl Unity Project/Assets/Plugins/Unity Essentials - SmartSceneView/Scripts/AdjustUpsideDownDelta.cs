using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEssentials.SmartSceneView.Extensions.EventEditor;

namespace UnityEssentials.SmartSceneView
{
    /// <summary>
    /// 
    /// </summary>
    [InitializeOnLoad]
    public static class AdjustUpsideDownDelta
    {
        static AdjustUpsideDownDelta()
        {
            SceneView.duringSceneGui += DurringSceneGUI;
        }

        private static void DurringSceneGUI(SceneView sceneView)
        {
            if (EditorPrefs.GetBool(UnityEssentialsPreferences.ADJUST_UPSIDE_DOWN_DELTA, UnityEssentialsPreferences.DEFAULT_ADJUST_UPSIDE_DOWN_DELTA))
            {
                AutomaticlyInverseDeltaWhenUpsideDown(sceneView, Vector3.up);
            }
        }

        private static void AutomaticlyInverseDeltaWhenUpsideDown(SceneView sceneView, Vector3 up)
        {
            if (CallBackIsMovingHandle.IsDraggingAny())
            {
                return;
            }

            float dotCamera = Dot(sceneView.camera.transform.up, up);
            if (dotCamera < 0)
            {
                if (Event.current.button == 0 || (Event.current.button == 1 && !Event.current.alt))
                {
                    Event.current.delta = new Vector2(-Event.current.delta.x, Event.current.delta.y);
                }
            }
        }
        /// <summary>
        /// retourne le vecteur de droite au vecteur A, selon l'axe Z
        /// </summary>
        /// <param name="a"></param>
        /// <param name="z"></param>
        /// <returns></returns>
        private static Vector3 _cachedCross = Vector3.zero;
        public static Vector3 Cross(Vector3 a, Vector3 z)
        {
            _cachedCross.x = a.y * z.z - a.z * z.y;
            _cachedCross.y = a.z * z.x - a.x * z.z;
            _cachedCross.z = a.x * z.y - a.y * z.x;
            return (_cachedCross);
        }
        /// <summary>
        /// Dot product de 2 vecteur, retourne n�gatif si l'angle > 90�, 0 si angle = 90, positif si moin de 90
        /// </summary>
        /// <param name="a">vecteur A</param>
        /// <param name="b">vecteur B</param>
        /// <returns>retourne n�gatif si l'angle > 90�</returns>
        public static float Dot(Vector3 a, Vector3 b)
        {
            return (a.x * b.x + a.y * b.y + a.z * b.z);
        }
    }
    
}