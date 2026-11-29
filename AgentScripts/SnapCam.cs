using System.IO;
using UnityEngine;

/// Renders one frame from a temporary camera to a PNG under Screenshots/ (camera is destroyed afterwards).
public static class SnapCam
{
    /// The real in-game look: current fog/ambient untouched, URP post-processing (bloom) on, player-like near/far planes.
    public static string ShotPost(string file, float px, float py, float pz, float tx, float ty, float tz, float fov)
    {
        var go = new GameObject("__SnapCamPost");
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.transform.position = new Vector3(px, py, pz);
            cam.transform.LookAt(new Vector3(tx, ty, tz));
            cam.fieldOfView = fov; cam.nearClipPlane = 0.01f; cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam).renderPostProcessing = true;
            var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes(Path.Combine("Screenshots", file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return "ok";
        }
        finally { Object.DestroyImmediate(go); }
    }

    public static string Shot(string file, float px, float py, float pz, float tx, float ty, float tz, float fov)
    {
        var go = new GameObject("__SnapCam");
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.transform.position = new Vector3(px, py, pz);
            cam.transform.LookAt(new Vector3(tx, ty, tz));
            cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.05f, 0.05f, 0.07f);
            var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt;
            var oldAmb = RenderSettings.ambientLight; RenderSettings.ambientLight = new Color(0.45f, 0.42f, 0.4f); // brighter for inspection only
            cam.Render();
            RenderSettings.ambientLight = oldAmb;
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            Directory.CreateDirectory("Screenshots");
            File.WriteAllBytes(Path.Combine("Screenshots", file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return "ok";
        }
        finally { Object.DestroyImmediate(go); }
    }
}
