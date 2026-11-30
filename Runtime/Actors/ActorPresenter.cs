using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NovelForge.Runtime
{
    // Owns the actors on stage: creates a view per character on first show, places views from
    // their scene-fraction state against the layout StageFitter pushes, animates moves. Hidden
    // views are parked (deactivated), not destroyed, so the next show reuses them.
    public class ActorPresenter : MonoBehaviour, IActorPresenter
    {
        private const int BaseSortingOrder = 10;

        [SerializeField] internal CharacterLibrary library;
        [SerializeField] internal Transform actorsRoot;

        internal IDeltaTimeSource TimeSource = new UnityDeltaTimeSource();

        private readonly Dictionary<string, ActorView> _views = new();
        // The last transform applied per character, so a layout push can re-place everyone.
        private readonly Dictionary<string, ActorState> _states = new();
        private ActorLayout _layout;

        public void ApplyLayout(ActorLayout layout)
        {
            _layout = layout;
            foreach (var pair in _states)
            {
                if (_views.TryGetValue(pair.Key, out ActorView view) && view != null && view.gameObject.activeSelf)
                    view.SetTransform(WorldPosition(pair.Value), WorldScale(pair.Value), BaseSortingOrder + pair.Value.Z);
            }
        }

        public IEnumerator ShowActor(ActorState state)
        {
            if (state == null || string.IsNullOrEmpty(state.CharacterId))
                yield break;
            if (library == null)
            {
                Debug.LogError("NovelForge: ActorPresenter is missing library — skipping actor.");
                yield break;
            }
            if (!library.TryGetCharacter(state.CharacterId, out var character))
            {
                Debug.LogError($"NovelForge: no character registered for id '{state.CharacterId}' — skipping actor.");
                yield break;
            }

            bool onScreen = _views.TryGetValue(state.CharacterId, out ActorView existing) && existing != null && existing.gameObject.activeSelf;
            if (!onScreen && string.IsNullOrEmpty(state.Emotion))
            {
                Debug.LogError($"NovelForge: 'show {state.CharacterId}' without an emotion — nothing to show yet.");
                yield break;
            }

            Sprite sprite = null;
            if (!string.IsNullOrEmpty(state.Emotion) && !character.TryGetSprite(state.Emotion, out sprite))
            {
                Debug.LogError($"NovelForge: character '{state.CharacterId}' has no sprite for emotion '{state.Emotion}' — leaving actor unchanged.");
                yield break;
            }

            ActorView view = EnsureView(state.CharacterId);
            _states[state.CharacterId] = state.Clone();
            // The transform first, so a fade-in starts at the right spot.
            view.SetTransform(WorldPosition(state), WorldScale(state), BaseSortingOrder + state.Z);
            if (sprite != null)
                yield return view.ShowSprite(sprite);
        }

        public IEnumerator MoveActor(string characterId, ActorState target, float seconds)
        {
            if (!TryGetActiveView(characterId, out ActorView view))
            {
                Debug.LogError($"NovelForge: actor '{characterId}' is not on screen — 'show' it before 'move'.");
                yield break;
            }
            _states[characterId] = target.Clone();
            yield return view.AnimateTo(WorldPosition(target), WorldScale(target), BaseSortingOrder + target.Z, seconds);
        }

        public void BeginMove(string characterId, ActorState target, float seconds)
        {
            if (!TryGetActiveView(characterId, out ActorView view))
            {
                Debug.LogError($"NovelForge: actor '{characterId}' is not on screen — 'show' it before 'move'.");
                return;
            }
            _states[characterId] = target.Clone();
            StartCoroutine(view.AnimateTo(WorldPosition(target), WorldScale(target), BaseSortingOrder + target.Z, seconds));
        }

        public IEnumerator HideActor(string characterId)
        {
            // Hiding an actor that is not on screen is a no-op, like an empty slot before.
            if (!TryGetActiveView(characterId, out ActorView view))
                yield break;
            _states.Remove(characterId);
            yield return view.HideSprite();
            view.gameObject.SetActive(false);
        }

        // Steps every fade-out in the same frame, so all actors leave together.
        public IEnumerator HideAllActors()
        {
            var fades = new List<IEnumerator>();
            foreach (var pair in _views)
            {
                if (pair.Value != null && pair.Value.gameObject.activeSelf)
                    fades.Add(pair.Value.HideSprite());
            }
            _states.Clear();

            while (fades.Count > 0)
            {
                fades.RemoveAll(fade => !fade.MoveNext());
                if (fades.Count > 0)
                    yield return null;
            }

            foreach (var pair in _views)
            {
                if (pair.Value != null)
                    pair.Value.gameObject.SetActive(false);
            }
        }

        public void ResetView()
        {
            StopAllCoroutines();   // a 'nowait' move still in flight dies here
            foreach (var pair in _views)
            {
                if (pair.Value == null)
                    continue;
                pair.Value.ResetView();
                pair.Value.gameObject.SetActive(false);
            }
            _states.Clear();
        }

        private bool TryGetActiveView(string characterId, out ActorView view)
        {
            view = null;
            return _views.TryGetValue(characterId, out view) && view != null && view.gameObject.activeSelf;
        }

        private ActorView EnsureView(string characterId)
        {
            if (_views.TryGetValue(characterId, out ActorView view) && view != null)
            {
                view.gameObject.SetActive(true);
                return view;
            }
            var go = new GameObject(characterId);
            go.transform.SetParent(actorsRoot != null ? actorsRoot : transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.color = new Color(1f, 1f, 1f, 0f);
            renderer.sortingOrder = BaseSortingOrder;
            view = go.AddComponent<ActorView>();
            view.spriteRenderer = renderer;
            view.TimeSource = TimeSource;
            _views[characterId] = view;
            return view;
        }

        private Vector3 WorldPosition(ActorState state) => new(
            _layout.LeftEdge + state.X * _layout.VisibleWidth,
            _layout.FloorY + state.Y * _layout.VisibleHeight,
            0f);

        private float WorldScale(ActorState state) => _layout.BaseScale * state.Scale;
    }
}
