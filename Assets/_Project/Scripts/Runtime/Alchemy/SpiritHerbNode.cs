using UnityEngine;

namespace Xianxia.Runtime
{
    public interface IInteractable
    {
        string PromptText { get; }
        Vector3 InteractPosition { get; }
        bool CanInteract { get; }
        Renderer[] HighlightRenderers { get; }
        Color HighlightColor { get; }
        void Interact(PlayerInteractionController interactor);
    }

    /// <summary>
    /// Harvestable Five-Element spirit herb node with gentle bob animation and timed respawn.
    /// </summary>
    public sealed class SpiritHerbNode : MonoBehaviour, IInteractable
    {
        public string herbId;
        public string displayName;
        public int harvestAmount = 1;
        public float respawnSeconds = 25f;
        public GameObject visualRoot;
        public Renderer[] highlightRenderers;
        public Color highlightColor = new Color(0.55f, 1.0f, 0.72f, 1f);

        private float _respawnTimer;
        private Vector3 _visualBaseLocalPos;
        private float _bobSeed;

        public string PromptText => $"按 [F] 采集 {displayName}";
        public Vector3 InteractPosition => transform.position;
        public bool CanInteract => _respawnTimer <= 0f;
        public Renderer[] HighlightRenderers => highlightRenderers;
        public Color HighlightColor => highlightColor;

        private void Awake()
        {
            _bobSeed = Random.Range(0f, 6.28f);
            if (visualRoot != null) _visualBaseLocalPos = visualRoot.transform.localPosition;
        }

        private void Update()
        {
            if (_respawnTimer > 0f)
            {
                _respawnTimer -= Time.deltaTime;
                if (_respawnTimer <= 0f && visualRoot != null) visualRoot.SetActive(true);
                return;
            }
            if (visualRoot != null)
            {
                float y = Mathf.Sin(Time.time * 2.1f + _bobSeed) * 0.055f;
                visualRoot.transform.localPosition = _visualBaseLocalPos + Vector3.up * y;
            }
        }

        public void Interact(PlayerInteractionController interactor)
        {
            if (!CanInteract || interactor == null) return;
            interactor.Inventory.AddHerb(herbId, harvestAmount);
            XianxiaProceduralSfx.PlayHerbPickup();
            interactor.ShowToast($"采集成功：{displayName} +{harvestAmount}");
            _respawnTimer = respawnSeconds;
            if (visualRoot != null) visualRoot.SetActive(false);
        }
    }
}
