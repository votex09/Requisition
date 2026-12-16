namespace TerraStorage.Common
{
    // Pure viewport math for the Crafting Tree: zooming keeps the graph point under the cursor
    // fixed, and panning is bounded so the viewport cannot be dragged completely off the graph.
    public static class CraftingTreeViewport
    {
        // Changes zoom while keeping the graph coordinate under the screen-space cursor in place.
        public static void ZoomAroundCursor(float contentX, float contentY,
            float mouseX, float mouseY, float oldZoom, float newZoom,
            ref float panX, ref float panY)
        {
            if (oldZoom <= 0f || newZoom <= 0f || oldZoom == newZoom)
                return;

            float graphX = (mouseX - contentX) / oldZoom - panX;
            float graphY = (mouseY - contentY) / oldZoom - panY;
            panX = (mouseX - contentX) / newZoom - graphX;
            panY = (mouseY - contentY) / newZoom - graphY;
        }

        // Clamps the pan so the visible graph-space viewport stays inside the graph bounds
        // (expanded by margin). When the whole graph fits in the viewport it is centered.
        public static void ClampPan(float graphMinX, float graphMinY, float graphMaxX, float graphMaxY,
            float contentW, float contentH, float zoom, float margin,
            ref float panX, ref float panY)
        {
            if (zoom <= 0f || contentW <= 0f || contentH <= 0f)
                return;

            float viewW = contentW / zoom;
            float viewH = contentH / zoom;
            ClampAxis(ref panX, graphMinX - margin, graphMaxX + margin, viewW);
            ClampAxis(ref panY, graphMinY - margin, graphMaxY + margin, viewH);
        }

        private static void ClampAxis(ref float pan, float min, float max, float viewSize)
        {
            float span = max - min;
            if (span <= viewSize)
            {
                float left = min + (span - viewSize) / 2f;
                pan = -left;
                return;
            }

            float clampedLeft = System.Math.Clamp(-pan, min, max - viewSize);
            pan = -clampedLeft;
        }
    }
}
