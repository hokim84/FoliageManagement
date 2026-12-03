using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>The map rendered straight down by an orthographic camera, without fog.</summary>
    internal sealed class TopCapture : MapCaptureMode
    {
        public override string Name => "top";

        public override Color32[] Draw(CaptureRequest request, MapCapture.Result result)
        {
            Vector3 size = request.Size;
            Vector3 origin = request.Origin;
            result.metrics = new { atmosphere = MapAtmosphere.Describe(request.Map) };
            return CaptureCamera.Render(request.Map, request.Width, request.Height, size.magnitude, camera =>
            {
                camera.orthographic = true;
                camera.orthographicSize = size.z / 2;
                camera.aspect = size.x / size.z;
                camera.transform.SetPositionAndRotation(
                    origin + new Vector3(size.x / 2, size.y + 60, size.z / 2), Quaternion.Euler(90, 0, 0));
                camera.nearClipPlane = 1;
                camera.farClipPlane = size.y + 200;
            }, fog: false);
        }
    }

    /// <summary>The map rendered in perspective from a compass direction and elevation (16:9, no grid).</summary>
    internal sealed class ViewCapture : MapCaptureMode
    {
        private const float FieldOfView = 50;

        public override string Name => "view";
        public override bool TopDown => false;

        public override Vector2Int ImageSize(TerrainData data, int size) => new Vector2Int(size, Mathf.RoundToInt(size * 9 / 16f));

        public override Color32[] Draw(CaptureRequest request, MapCapture.Result result)
        {
            MapCapture.ViewSettings view = request.View;
            TerrainData data = request.Data;
            Vector3 size = request.Size;
            Vector3 origin = request.Origin;
            Vector2 target = view.target ?? new Vector2(origin.x + size.x / 2, origin.z + size.z / 2);
            float u = Mathf.Clamp01((target.x - origin.x) / size.x), v = Mathf.Clamp01((target.y - origin.z) / size.z);
            var focus = new Vector3(target.x, origin.y + data.GetInterpolatedHeight(u, v), target.y);
            float distance = view.distance > 0 ? view.distance : new Vector2(size.x, size.z).magnitude * 0.8f;
            if (!(view.elevation >= 5 && view.elevation <= 89))
                throw new ArgumentException("Choose a view elevation from 5 to 89 degrees.");
            // Azimuth is the compass direction the camera looks toward: 0 north, 90 east.
            var rotation = Quaternion.Euler(view.elevation, view.azimuth, 0);
            Vector3 position = focus - rotation * Vector3.forward * distance;
            float minimumY = origin.y + CaptureShading.SampleWorld(request.Map, data, position) + 2;
            position.y = Mathf.Max(position.y, minimumY);
            object camera = new
            {
                position = new { position.x, position.y, position.z },
                lookingAt = new { focus.x, focus.y, focus.z },
                view.azimuth, view.elevation, distance, fieldOfView = 50
            };
            result.metrics = new { camera };
            int width = request.Width, height = request.Height;
            return CaptureCamera.Render(request.Map, width, height, distance + size.magnitude, c =>
            {
                c.orthographic = false;
                c.fieldOfView = FieldOfView;
                c.aspect = (float)width / height;
                c.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position));
                c.nearClipPlane = 0.3f;
                c.farClipPlane = distance + size.magnitude * 2;
            });
        }

        public override string Orientation(CaptureRequest request, float gridStep, bool overlay) =>
            "Perspective view; see metrics.camera for where it looks from.";
    }
}
