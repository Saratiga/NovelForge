using UnityEngine;

namespace NovelForge.UI
{
    // Fits the world-space stage to any aspect ratio: the camera zooms so backgrounds cover the screen,
    // cover renderers (backgrounds, CG, effects) scale to fill it, and actor slots sit at fractions of the visible width.
    // Refits when the screen size changes or a cover renderer gets a new sprite.
    public class StageFitter : MonoBehaviour
    {
        [SerializeField] internal Camera stageCamera;
        [SerializeField] internal SpriteRenderer[] coverRenderers = new SpriteRenderer[0];
        [SerializeField] internal Transform[] actorSlots = new Transform[0];
        [SerializeField] internal float[] actorFractions = new float[0];
        [SerializeField] internal float referenceHeightUnits = 10.8f;
        [SerializeField] internal float backgroundWidthUnits = 19.2f;

        private float _lastAspect;
        private Sprite[] _lastSprites = new Sprite[0];

        public void Configure(Camera camera, SpriteRenderer[] covers, Transform[] slots, float[] fractions,
            float referenceHeightUnits = 10.8f, float backgroundWidthUnits = 19.2f)
        {
            stageCamera = camera;
            coverRenderers = covers ?? new SpriteRenderer[0];
            actorSlots = slots ?? new Transform[0];
            actorFractions = fractions ?? new float[0];
            this.referenceHeightUnits = referenceHeightUnits;
            this.backgroundWidthUnits = backgroundWidthUnits;
            if (actorFractions.Length != actorSlots.Length)
                Debug.LogWarning($"NovelForge: StageFitter has {actorSlots.Length} slots but {actorFractions.Length} fractions.");
            _lastAspect = float.NaN;
        }

        private void Start() => Refit();

        private void LateUpdate()
        {
            if (stageCamera == null)
                return;
            if (!Mathf.Approximately(stageCamera.aspect, _lastAspect) || SpritesChanged())
                Refit();
        }

        public void Refit()
        {
            if (stageCamera == null)
                return;

            float aspect = stageCamera.aspect;
            if (!StageLayout.IsUsableAspect(aspect))
                return;
            float ortho = StageLayout.CoverOrthoSize(aspect, backgroundWidthUnits, referenceHeightUnits);
            stageCamera.orthographicSize = ortho;
            float visibleHeight = 2f * ortho;
            float visibleWidth = visibleHeight * aspect;
            Vector3 center = stageCamera.transform.position;

            if (_lastSprites.Length != coverRenderers.Length)
                _lastSprites = new Sprite[coverRenderers.Length];
            for (int i = 0; i < coverRenderers.Length; i++)
            {
                SpriteRenderer cover = coverRenderers[i];
                _lastSprites[i] = cover != null ? cover.sprite : null;
                if (cover == null || cover.sprite == null)
                    continue;
                Vector2 size = cover.sprite.bounds.size;
                float scale = StageLayout.CoverScale(size.x, size.y, visibleWidth, visibleHeight);
                cover.transform.localScale = new Vector3(scale, scale, 1f);
                cover.transform.position = new Vector3(center.x, center.y, cover.transform.position.z);
            }

            float actorScale = visibleHeight / referenceHeightUnits;
            for (int i = 0; i < actorSlots.Length && i < actorFractions.Length; i++)
            {
                Transform slot = actorSlots[i];
                if (slot == null)
                    continue;
                float x = center.x + StageLayout.SlotX(actorFractions[i], ortho, aspect);
                slot.position = new Vector3(x, center.y - ortho, slot.position.z);
                slot.localScale = new Vector3(actorScale, actorScale, 1f);
            }

            _lastAspect = aspect;
        }

        private bool SpritesChanged()
        {
            if (_lastSprites.Length != coverRenderers.Length)
                return true;
            for (int i = 0; i < coverRenderers.Length; i++)
            {
                if (coverRenderers[i] != null && coverRenderers[i].sprite != _lastSprites[i])
                    return true;
            }
            return false;
        }
    }
}
