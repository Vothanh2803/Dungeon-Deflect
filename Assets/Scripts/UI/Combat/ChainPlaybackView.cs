using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// EXECUTE (22/10, claude/EXECUTE_CARDS.md): the chain cards come down into the hand panel and act with the player.
//   ChainExecuted : the hand panel stays up (ContextPanel held); HandView hides the leftover hand, DRAW, deck, pips.
//   ChainStarted  : every chained card unfolds from its CHAIN chip into the panel (compile groups fanned, link above).
//   ActionStarted : the card lifts (no glow frame, 22/10). A compile group slams together, flashes, the compile card pops
//                   (0.19 s, inside the dash; a hit that comes first finishes it at once).
//   HitLanded     : a light kick toward the enemy (small lean) with a buzz on top (fast left-right jitter on whole
//                   art pixels, fading) + 1 white frame;
//                   the last hit of the action buzzes harder.
//   HitBlocked    : a dull shake.
//   EffectApplied : the card shakes, its icon pops out and flies to where the effect lives (status chip, HP bar, the
//                   Attack cards after a Sharpen / Empower), which bounces when it lands. The old texts stay.
//   ActionFinished: down, dimmed, check mark. After the last action (or on ChainFinished): all cards sweep into
//                   DISCARD, then the panel is released (it slides away as before).
// Pure listener: ChainExecutor never waits for it, the turn is not longer. Built at runtime by HandView.
// Unfold / sweep run on real time; the reactions run on game time (they freeze in hitstop, slow down in slow motion).
public class ChainPlaybackView : MonoBehaviour
{
    private class Card
    {
        public CardView view;
        public RectTransform motion;   // reactions move this child; the card itself is moved by the layout
        public Image flash;
        public Image flame;
    }

    private class Group
    {
        public ChainAction action;
        public readonly List<Card> cards = new List<Card>();
        public Vector2 slot;
        public Image link;
        public Sequence merge;
        public bool isMerged;
        public bool isSharpened;
        public int hits;
        public bool isDone;   // finished once: a Loop replay lights it again
    }

    private struct Target
    {
        public Sprite icon;
        public Func<Vector3> position;   // world position, read every frame (status chips move when one appears)
        public Action arrived;
    }

    [Header("Layout (canvas units)")]
    [SerializeField] private float groupGap = 40f;
    [SerializeField] private float compileFan = 56f;
    [SerializeField] private float compileFanAngle = 4f;
    [SerializeField] private float activeLift = 24f;
    [SerializeField] private float activeScale = 1.08f;
    [SerializeField] private float doneDrop = 8f;

    [Header("Unfold / sweep (real seconds)")]
    [SerializeField] private float unfoldDuration = 0.22f;
    [SerializeField] private float unfoldStagger = 0.03f;
    [SerializeField] private float sweepDuration = 0.22f;
    [SerializeField] private float sweepStagger = 0.03f;

    [Header("Reactions (game seconds)")]
    [SerializeField] private float liftDuration = 0.12f;
    [SerializeField] private float mergeSlam = 0.08f;
    [SerializeField] private float mergeFlash = 0.03f;
    [SerializeField] private float mergePop = 0.08f;
    [Tooltip("Hit buzz size at its start (canvas units; 4 = 1 art px). It fades to 0.")]
    [SerializeField] private float buzzStrength = 6f;
    [SerializeField] private float buzzDuration = 0.18f;
    [Tooltip("Direction changes per second (higher = finer buzz).")]
    [SerializeField] private float buzzRate = 45f;
    [Tooltip("Light kick toward the enemy under the buzz (canvas units; the old kick was 22).")]
    [SerializeField] private float kickDistance = 10f;
    [Tooltip("Lean of the kick in degrees (the old kick was 7).")]
    [SerializeField] private float kickAngle = 3f;
    [Tooltip("Buzz / kick size multiplier on the last hit of the action.")]
    [SerializeField] private float lastHitBuzz = 1.5f;
    [SerializeField] private float iconPop = 0.1f;
    [SerializeField] private float iconFlight = 0.3f;
    [SerializeField] private float iconArc = 120f;

    private CombatUISkinSO skin;
    private PlayerTurnController turn;
    private ChainExecutor executor;
    private CardView template;
    private RectTransform discard;
    private ContextPanel panel;
    private ChainBarView chainBar;   // 09/12: removed from the scene (developer); kept as an optional source
    private ChainExpandedView expandedView;
    private StatusEffectsView statusView;
    private PlayerController player;
    private RectTransform playerBar;
    private RectTransform fxLayer;

    private readonly List<Group> groups = new List<Group>();
    private bool isHeld;
    private bool isSwept;
    private bool hasLooped;   // only the first Loop (not in slot 1) replays, like ChainExecutor.BuildOrder
    private Tween releaseTween;

    public void Setup(CombatUISkinSO uiSkin, PlayerTurnController turnController, CardView cardTemplate,
                      RectTransform discardPile, ContextPanel handPanel)
    {
        skin = uiSkin;
        turn = turnController;
        executor = turn != null ? turn.Executor : null;
        template = cardTemplate;
        discard = discardPile;
        panel = handPanel;
        if (turn == null || executor == null || template == null || skin == null)
        {
            enabled = false;
            return;
        }

        chainBar = FindAnyObjectByType<ChainBarView>();
        expandedView = FindAnyObjectByType<ChainExpandedView>(FindObjectsInactive.Include);
        statusView = FindAnyObjectByType<StatusEffectsView>(FindObjectsInactive.Include);
        player = FindAnyObjectByType<PlayerController>();
        BuildFxLayer();

        turn.ChainExecuted += HandleChainExecuted;
        executor.ChainStarted += HandleChainStarted;
        executor.ActionStarted += HandleActionStarted;
        executor.HitLanded += HandleHitLanded;
        executor.HitBlocked += HandleHitBlocked;
        executor.EffectApplied += HandleEffectApplied;
        executor.ActionFinished += HandleActionFinished;
        executor.ChainFinished += HandleChainFinished;
    }

    private void OnDestroy()
    {
        if (turn != null) turn.ChainExecuted -= HandleChainExecuted;
        if (executor != null)
        {
            executor.ChainStarted -= HandleChainStarted;
            executor.ActionStarted -= HandleActionStarted;
            executor.HitLanded -= HandleHitLanded;
            executor.HitBlocked -= HandleHitBlocked;
            executor.EffectApplied -= HandleEffectApplied;
            executor.ActionFinished -= HandleActionFinished;
            executor.ChainFinished -= HandleChainFinished;
        }
        releaseTween?.Kill();
        if (fxLayer != null) Destroy(fxLayer.gameObject);
    }

    // Flying icons go over the HUD (HP bar, status chips) but under the card details / pause / result.
    private void BuildFxLayer()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) return;
        canvas = canvas.rootCanvas;
        fxLayer = UIFactory.CreateRect("ChainFx", canvas.transform);
        UIFactory.Stretch(fxLayer);
        CardDetailView details = FindAnyObjectByType<CardDetailView>(FindObjectsInactive.Include);
        if (details != null && details.transform.parent == canvas.transform) fxLayer.SetSiblingIndex(details.transform.GetSiblingIndex());
    }

    // ---------- Chain start ----------

    private void HandleChainExecuted()
    {
        Clear();
        isHeld = true;
        if (panel != null) panel.SetHeld(true);
        // Safety: a chain that never starts must not keep the panel up.
        releaseTween = DOVirtual.DelayedCall(0.5f, () =>
        {
            if (groups.Count == 0 && !executor.IsRunning) Release();
        }, true).SetLink(gameObject);
    }

    private void HandleChainStarted(IReadOnlyList<ChainAction> actions)
    {
        releaseTween?.Kill();
        Clear();
        Vector2 size = template.Rect.sizeDelta;

        float total = 0f;
        foreach (ChainAction action in actions) total += size.x + (action.Cards.Count - 1) * compileFan;
        total += groupGap * Mathf.Max(0, actions.Count - 1);

        float x = -total * 0.5f;
        int order = 0;
        foreach (ChainAction action in actions)
        {
            int count = action.Cards.Count;
            float width = size.x + (count - 1) * compileFan;
            Group group = new Group { action = action, slot = new Vector2(x + width * 0.5f, 0f) };
            x += width + groupGap;

            for (int j = 0; j < count; j++)
            {
                Card card = CreateCard(action.Cards[j], null);
                // Unfolds from the card's chain slot: the compact bar's chip, else (09/12, bar removed) the chain path slot.
                RectTransform chip = chainBar != null ? chainBar.GetChip(action.SlotStart + j) : null;
                if (chip == null && expandedView != null) chip = expandedView.GetSlotRect(action.SlotStart + j);
                if (chip != null) card.view.Rect.position = chip.position;
                card.view.Rect.localScale = Vector3.one * 0.33f;

                float delay = order++ * unfoldStagger;
                card.view.Rect.DOAnchorPos(FanPosition(group, j, count), unfoldDuration).SetDelay(delay).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(card.view.gameObject);
                card.view.Rect.DOScale(1f, unfoldDuration).SetDelay(delay).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(card.view.gameObject);
                card.view.Rect.DOLocalRotate(new Vector3(0f, 0f, FanAngle(j, count)), unfoldDuration).SetDelay(delay).SetUpdate(true).SetLink(card.view.gameObject);
                group.cards.Add(card);
            }

            if (count > 1)
            {
                group.link = UIFactory.CreateImage("Link", transform, skin.iconLink, skin.momentumLight);
                Vector2 linkSize = UIFactory.ArtSize(skin, skin.iconLink, new Vector2(12, 12)) * 0.75f;
                UIFactory.Place(group.link.rectTransform, UIFactory.Center, group.slot + new Vector2(0f, size.y * 0.5f + 28f), linkSize);
                group.link.color = new Color(skin.momentumLight.r, skin.momentumLight.g, skin.momentumLight.b, 0f);
                group.link.DOFade(1f, 0.1f).SetDelay(order * unfoldStagger + unfoldDuration * 0.5f).SetUpdate(true).SetLink(group.link.gameObject);
            }
            groups.Add(group);
        }
    }

    private Vector2 FanPosition(Group group, int index, int count) =>
        group.slot + new Vector2((index - (count - 1) * 0.5f) * compileFan, 0f);

    private float FanAngle(int index, int count) => count > 1 ? -(index - (count - 1) * 0.5f) * compileFanAngle * 2f / Mathf.Max(1, count - 1) : 0f;

    private Card CreateCard(CardInstance instance, CardDataSO data)
    {
        CardView view = Instantiate(template, transform);
        view.name = instance != null ? $"Chain_{instance.Data.CardId}_{instance.Id}" : $"Chain_{data.CardId}";
        view.gameObject.SetActive(true);
        if (instance != null) view.Show(instance);
        else view.Show(data);
        view.IsDraggable = false;
        view.Group.alpha = 1f;
        view.Group.blocksRaycasts = false;
        view.SetHighlighted(false);
        view.Rect.localRotation = Quaternion.identity;

        RectTransform motion = UIFactory.CreateRect("Motion", view.transform);
        UIFactory.Stretch(motion);
        List<Transform> parts = new List<Transform>();
        foreach (Transform child in view.transform)
            if (child != motion) parts.Add(child);
        foreach (Transform part in parts) part.SetParent(motion, true);   // same drawing order: highlight, frame, art, texts

        Image flash = UIFactory.CreateImage("Flash", motion, null, new Color(1f, 1f, 1f, 0f));
        UIFactory.Stretch(flash.rectTransform, skin.artScale);   // the dark outline stays
        return new Card { view = view, motion = motion, flash = flash };
    }

    // ---------- Actions ----------

    private Group Find(ChainAction action)
    {
        foreach (Group group in groups)
            if (group.action == action) return group;
        return null;
    }

    private void HandleActionStarted(int index, ChainAction action)
    {
        Group group = Find(action);
        if (group == null) return;
        if (group.isDone) Revive(group);   // Loop replay
        if (group.cards.Count > 1) Merge(group);
        else if (group.cards.Count == 1) Lift(group.cards[0], group.slot);
    }

    // A card played once comes back for the Loop replay: no check, not dimmed, back up in its slot (as before it played).
    private void Revive(Group group)
    {
        group.isDone = false;
        group.hits = 0;
        for (int i = 0; i < group.cards.Count; i++)
        {
            Card card = group.cards[i];
            if (card.view == null) continue;
            Transform check = card.motion.Find("Done");
            if (check != null) Destroy(check.gameObject);
            card.view.SetDimmed(false);
            card.view.Group.DOKill();
            card.view.Group.alpha = 1f;

            RectTransform rect = card.view.Rect;
            rect.DOKill();
            rect.DOAnchorPos(FanPosition(group, i, group.cards.Count), liftDuration).SetEase(Ease.OutCubic).SetLink(rect.gameObject);
            rect.DOScale(1f, liftDuration).SetLink(rect.gameObject);
        }
    }

    // The Loop is done: the cards before it go back to how they were, ready to play again.
    private void ReviveBefore(Group loop)
    {
        foreach (Group group in groups)
        {
            if (group == loop) break;
            if (!group.isDone) continue;
            Revive(group);
            foreach (Card card in group.cards)
                if (card.view != null) Flash(card, 0.35f, 0.12f);
        }
    }

    private void Lift(Card card, Vector2 slot)
    {
        RectTransform rect = card.view.Rect;
        rect.DOKill();
        rect.SetAsLastSibling();
        rect.DOAnchorPos(slot + Vector2.up * activeLift, liftDuration).SetEase(Ease.OutCubic).SetLink(rect.gameObject);
        rect.DOScale(activeScale, liftDuration).SetEase(Ease.OutCubic).SetLink(rect.gameObject);
        rect.DOLocalRotate(Vector3.zero, liftDuration).SetLink(rect.gameObject);
    }

    // The linked cards slam together, flash white, and the compile card pops out of them.
    private void Merge(Group group)
    {
        Vector2 center = group.slot + Vector2.up * activeLift;
        if (group.link != null)
        {
            Destroy(group.link.gameObject);
            group.link = null;
        }

        Sequence sequence = DOTween.Sequence().SetLink(gameObject);
        foreach (Card card in group.cards)
        {
            RectTransform rect = card.view.Rect;
            rect.DOKill();
            sequence.Join(rect.DOAnchorPos(center, mergeSlam).SetEase(Ease.InQuad));
            sequence.Join(rect.DOLocalRotate(Vector3.zero, mergeSlam));
            sequence.Join(rect.DOScale(activeScale, mergeSlam));
        }
        sequence.AppendCallback(() =>
        {
            foreach (Card card in group.cards) Flash(card, 1f, mergeFlash + 0.05f);
        });
        sequence.AppendInterval(mergeFlash);
        sequence.AppendCallback(() => FinishMerge(group));
        group.merge = sequence;
    }

    private void FinishMerge(Group group)
    {
        if (group.isMerged) return;
        group.isMerged = true;
        group.merge?.Kill();

        foreach (Card old in group.cards)
            if (old.view != null) Destroy(old.view.gameObject);
        group.cards.Clear();

        Card card = CreateCard(null, group.action.Data);
        RectTransform rect = card.view.Rect;
        rect.anchoredPosition = group.slot + Vector2.up * activeLift;
        rect.localScale = Vector3.one * activeScale * 1.3f;
        rect.SetAsLastSibling();
        rect.DOScale(activeScale, mergePop).SetEase(Ease.OutBack).SetLink(rect.gameObject);
        Flash(card, 0.7f, 0.1f);
        if (group.isSharpened) AddFlame(card);
        group.cards.Add(card);
        Sparks(rect.anchoredPosition);
    }

    // A hit (or an effect) that comes before the merge is over finishes it at once.
    private Card Current(Group group)
    {
        if (group == null) return null;
        if (!group.isMerged && group.cards.Count > 1 && group.merge != null) FinishMerge(group);
        return group.cards.Count > 0 && group.cards[0].view != null ? group.cards[0] : null;
    }

    private void HandleHitLanded(ChainAction action, int damage)
    {
        Group group = Find(action);
        Card card = Current(group);
        if (card == null) return;
        group.hits++;
        float strength = group.hits >= action.Data.HitDamages.Length ? lastHitBuzz : 1f;
        Buzz(card, strength);
        Flash(card, 0.85f, 0.06f);
    }

    // Kick: out toward the enemy in the first 15 %, then back. Buzz on top: left-right every 1/buzzRate s (a little
    // up / down too), fading to 0. Position snapped to whole art pixels.
    private void Buzz(Card card, float strength)
    {
        RectTransform motion = card.motion;
        motion.DOKill(true);
        motion.anchoredPosition = Vector2.zero;
        float step = Mathf.Max(1, skin.artScale);
        DOVirtual.Float(0f, 1f, buzzDuration, p =>
        {
            if (motion == null) return;
            int tick = Mathf.FloorToInt(p * buzzDuration * buzzRate);
            float size = buzzStrength * strength * (1f - p);
            float kick = p < 0.15f ? p / 0.15f : (1f - (p - 0.15f) / 0.85f) * (1f - (p - 0.15f) / 0.85f);
            float x = kickDistance * strength * kick + (tick % 2 == 0 ? 1f : -1f) * size;
            float y = ((tick * 7) % 3 - 1) * size * 0.5f;
            motion.anchoredPosition = new Vector2(Mathf.Round(x / step) * step, Mathf.Round(y / step) * step);
            motion.localRotation = Quaternion.Euler(0f, 0f, -kickAngle * strength * kick);
        }).SetEase(Ease.Linear).SetTarget(motion).SetLink(motion.gameObject)
          .OnKill(() =>
          {
              if (motion == null) return;
              motion.anchoredPosition = Vector2.zero;
              motion.localRotation = Quaternion.identity;
          });
        motion.DOPunchScale(Vector3.one * 0.03f * strength, buzzDuration, 2, 0.5f).SetLink(motion.gameObject);
    }

    private void HandleHitBlocked(ChainAction action)
    {
        Group group = Find(action);
        Card card = Current(group);
        if (card == null) return;
        group.hits++;
        card.motion.DOKill(true);
        card.motion.DOShakeAnchorPos(0.2f, new Vector2(8f, 0f), 20, 0f, false, true).SetLink(card.motion.gameObject);
    }

    private void HandleEffectApplied(ChainAction action)
    {
        Group group = Find(action);
        Card card = Current(group);
        if (card == null) return;

        card.motion.DOKill(true);
        card.motion.DOShakeAnchorPos(0.25f, new Vector2(10f, 4f), 24, 90f, false, true).SetLink(card.motion.gameObject);
        card.motion.DOPunchScale(Vector3.one * 0.1f, 0.25f, 4, 0.5f).SetLink(card.motion.gameObject);
        Flash(card, 0.5f, 0.1f);

        List<Target> targets = GetTargets(group);
        if (targets.Count == 0) targets.Add(new Target { icon = skin.GetTypeIcon(action.Data) });   // pops on the card only
        Vector3 start = card.view.Rect.TransformPoint(new Vector3(0f, card.view.Rect.rect.height * 0.2f, 0f));
        for (int i = 0; i < targets.Count; i++) Launch(targets[i], start, skin.GetTypeColor(action.Data), i * 0.04f);
    }

    private void HandleActionFinished(int index, ChainAction action)
    {
        Group group = Find(action);
        if (group == null) return;
        Current(group);
        group.isDone = true;

        foreach (Card card in group.cards)
        {
            if (card.view == null) continue;
            RectTransform rect = card.view.Rect;
            rect.DOKill();
            rect.DOAnchorPos(group.slot + Vector2.down * doneDrop, liftDuration).SetEase(Ease.OutCubic).SetLink(rect.gameObject);
            rect.DOScale(1f, liftDuration).SetLink(rect.gameObject);
            card.view.SetHighlighted(false);
            card.view.SetDimmed(true);
            card.view.Group.DOFade(0.7f, liftDuration).SetLink(rect.gameObject);
            if (card.flame != null) Destroy(card.flame.gameObject);

            Image check = UIFactory.CreateImage("Done", card.motion, skin.iconCheck, skin.heal);
            UIFactory.Place(check.rectTransform, UIFactory.TopRight, new Vector2(0.5f, 0.5f), new Vector2(-6f, -6f),
                            UIFactory.ArtSize(skin, skin.iconCheck, new Vector2(12, 12)) * 0.75f);
        }

        bool isLast = executor != null ? executor.IsLastStep : index == groups.Count - 1;
        if (!hasLooped && index > 0 && ChainExecutor.IsLoop(action.Data))
        {
            hasLooped = true;
            if (!isLast) ReviveBefore(group);   // the replays come right after it
        }
        if (isLast) Sweep();   // Loop: after its replays
    }

    private void HandleChainFinished()
    {
        if (groups.Count == 0)
        {
            Release();
            return;
        }
        Sweep();   // the enemy died before the last card: the cards left go too
    }

    // ---------- End ----------

    private void Sweep()
    {
        if (isSwept) return;
        isSwept = true;

        int order = 0;
        foreach (Group group in groups)
        {
            if (group.link != null) group.link.DOFade(0f, 0.1f).SetUpdate(true).SetLink(group.link.gameObject);
            group.merge?.Kill();
            foreach (Card card in group.cards)
            {
                if (card.view == null) continue;
                RectTransform rect = card.view.Rect;
                rect.DOKill();
                card.motion.DOKill(true);
                Vector3 target = discard != null ? discard.position : rect.position + Vector3.down * 300f;
                GameObject cardObject = card.view.gameObject;
                Sequence sequence = DOTween.Sequence().SetUpdate(true).SetLink(cardObject).SetDelay(order++ * sweepStagger);
                sequence.Append(rect.DOMove(target, sweepDuration).SetEase(Ease.InCubic));
                sequence.Join(rect.DOScale(0.45f, sweepDuration));
                sequence.Join(rect.DOLocalRotate(Vector3.zero, sweepDuration));
                sequence.Join(card.view.Group.DOFade(0f, sweepDuration).SetEase(Ease.InQuad));
                sequence.OnComplete(() => Destroy(cardObject));
            }
        }

        float total = order > 0 ? (order - 1) * sweepStagger + sweepDuration : 0f;
        releaseTween?.Kill();
        releaseTween = DOVirtual.DelayedCall(total + 0.02f, Release, true).SetLink(gameObject);
    }

    private void Release()
    {
        if (!isHeld) return;
        isHeld = false;
        if (panel != null) panel.SetHeld(false);
    }

    private void Clear()
    {
        releaseTween?.Kill();
        foreach (Group group in groups) group.merge?.Kill();
        groups.Clear();
        isSwept = false;
        hasLooped = false;
        for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
    }

    // ---------- Effect icons ----------

    private List<Target> GetTargets(Group group)
    {
        List<Target> targets = new List<Target>();
        CardDataSO data = group.action.Data;

        if (data.CardType == CardType.Defense)
        {
            if (data.DamageReduction > 0f) targets.Add(StatusTarget(0, skin.iconShield));
            if (data.PostureGainBonus > 0f) targets.Add(StatusTarget(1, skin.iconCounter));
            if (data.DeflectWindowBonus > 0f || data.TapDeflectsHeavy) targets.Add(StatusTarget(2, skin.iconEye));
            return Existing(targets);
        }

        switch (data.BuffKind)
        {
            case BuffKind.Heal:
                targets.Add(HealthTarget());
                break;
            case BuffKind.Regen:
                if (data.BuffValue > 0) targets.Add(HealthTarget());
                targets.Add(StatusTarget(5, skin.iconHeart));
                break;
            case BuffKind.Sharpen:
            case BuffKind.Empower:
                // The Attack cards after it in the chain: they keep a flame until they strike.
                for (int g = groups.IndexOf(group) + 1; g < groups.Count; g++)
                {
                    Group attack = groups[g];
                    if (attack.action.Data.CardType != CardType.Attack) continue;
                    for (int c = 0; c < attack.cards.Count; c++) targets.Add(CardTarget(attack, c));
                }
                break;
            case BuffKind.Momentum:
                targets.Add(StatusTarget(3, skin.iconStar));
                break;
            case BuffKind.Loop:
                break;   // pops on the card only
            default:
                targets.Add(StatusTarget(4, skin.iconCard));
                break;
        }
        return Existing(targets);
    }

    private static List<Target> Existing(List<Target> targets)
    {
        targets.RemoveAll(target => target.position == null);
        return targets;
    }

    private Target StatusTarget(int index, Sprite icon)
    {
        RectTransform chip = statusView != null ? statusView.GetChip(index) : null;
        if (chip == null) return new Target { icon = icon };
        Transform chipIcon = chip.Find("Icon");
        Transform point = chipIcon != null ? chipIcon : chip;
        return new Target { icon = icon, position = () => Center(point), arrived = () => Punch(chip, 0.3f) };
    }

    private Target HealthTarget()
    {
        RectTransform bar = FindPlayerBar();
        if (bar == null) return new Target { icon = skin.iconHeart };
        return new Target { icon = skin.iconHeart, position = () => Center(bar), arrived = () => Punch(bar, 0.12f) };
    }

    private Target CardTarget(Group group, int index)
    {
        return new Target
        {
            icon = skin.iconFlame,
            position = () =>
            {
                Card card = group.cards.Count > 0 ? group.cards[Mathf.Min(index, group.cards.Count - 1)] : null;
                if (card == null || card.view == null) return transform.position;
                Rect rect = card.motion.rect;
                return card.motion.TransformPoint(new Vector3(rect.xMax - 6f, rect.yMax - 6f, 0f));
            },
            arrived = () =>
            {
                group.isSharpened = true;
                foreach (Card card in group.cards)
                {
                    if (card.view == null) continue;
                    AddFlame(card);
                    Punch(card.motion, 0.12f);
                }
            },
        };
    }

    private RectTransform FindPlayerBar()
    {
        if (playerBar != null) return playerBar;
        if (player == null) return null;
        foreach (PixelHealthBarView bar in FindObjectsByType<PixelHealthBarView>(FindObjectsSortMode.None))
            if (bar.Target == player.PlayerHealth) playerBar = (RectTransform)bar.transform;
        return playerBar;
    }

    private static Vector3 Center(Transform point)
    {
        if (point == null) return Vector3.zero;
        RectTransform rect = point as RectTransform;
        return rect != null ? rect.TransformPoint(rect.rect.center) : point.position;
    }

    // Pops out of the card (iconPop), then flies along an arc to the target (iconFlight) with 2 trailing dots.
    // No target: it pops, rises a little and fades on the card.
    private void Launch(Target target, Vector3 startWorld, Color color, float delay)
    {
        if (fxLayer == null || target.icon == null) return;

        Image icon = UIFactory.CreateImage("EffectIcon", fxLayer, target.icon);
        icon.rectTransform.sizeDelta = UIFactory.ArtSize(skin, target.icon, new Vector2(12, 12));
        icon.rectTransform.localScale = Vector3.zero;
        Image[] dots = new Image[2];
        for (int i = 0; i < dots.Length; i++)
        {
            dots[i] = UIFactory.CreateImage("Dot", fxLayer, null, new Color(color.r, color.g, color.b, 0f));
            dots[i].rectTransform.sizeDelta = Vector2.one * (3 - i) * skin.artScale;
        }

        Vector2 start = fxLayer.InverseTransformPoint(startWorld);
        Vector2 top = start + Vector2.up * 30f;
        float total = iconPop + iconFlight;
        icon.rectTransform.anchoredPosition = start;

        DOVirtual.Float(0f, total, total, time =>
        {
            if (icon == null) return;
            RectTransform rect = icon.rectTransform;
            if (time < iconPop)
            {
                float p = time / iconPop;
                rect.anchoredPosition = Vector2.Lerp(start, top, 1f - (1f - p) * (1f - p));
                rect.localScale = Vector3.one * (p < 0.6f ? Mathf.Lerp(0f, 1.3f, p / 0.6f) : Mathf.Lerp(1.3f, 1f, (p - 0.6f) / 0.4f));
                return;
            }

            float q = (time - iconPop) / iconFlight;
            if (target.position == null)
            {
                rect.anchoredPosition = top + Vector2.up * 20f * q;
                icon.color = new Color(1f, 1f, 1f, 1f - q * q);
                rect.localScale = Vector3.one;
                return;
            }

            Vector2 end = fxLayer.InverseTransformPoint(target.position());
            rect.anchoredPosition = Arc(top, end, Ease01(q));
            rect.localScale = Vector3.one * Mathf.Lerp(1f, 0.75f, q);
            for (int i = 0; i < dots.Length; i++)
            {
                float trail = q - 0.1f * (i + 1);
                if (dots[i] == null) continue;
                dots[i].color = new Color(color.r, color.g, color.b, trail > 0f ? 1f : 0f);
                dots[i].rectTransform.anchoredPosition = Arc(top, end, Ease01(Mathf.Max(0f, trail)));
            }
        }).SetDelay(delay).SetEase(Ease.Linear).SetLink(icon.gameObject)
          .OnComplete(() => target.arrived?.Invoke())
          .OnKill(() =>
          {
              if (icon != null) Destroy(icon.gameObject);
              foreach (Image dot in dots)
                  if (dot != null) Destroy(dot.gameObject);
          });
    }

    private Vector2 Arc(Vector2 from, Vector2 to, float p) => Vector2.Lerp(from, to, p) + Vector2.up * iconArc * 4f * p * (1f - p);

    private static float Ease01(float p) => 1f - Mathf.Cos(Mathf.Clamp01(p) * Mathf.PI * 0.5f);   // speeds up into the target

    // ---------- Small parts ----------

    private void AddFlame(Card card)
    {
        if (card.flame != null || card.view == null) return;
        card.flame = UIFactory.CreateImage("Flame", card.motion, skin.iconFlame);
        UIFactory.Place(card.flame.rectTransform, UIFactory.TopRight, new Vector2(0.5f, 0.5f), new Vector2(-6f, -6f),
                        UIFactory.ArtSize(skin, skin.iconFlame, new Vector2(12, 12)) * 0.75f);
        card.flame.rectTransform.SetAsLastSibling();
    }

    private void Flash(Card card, float alpha, float duration)
    {
        if (card.flash == null) return;
        card.flash.DOKill();
        card.flash.color = new Color(1f, 1f, 1f, alpha);
        card.flash.DOFade(0f, duration).SetEase(Ease.InQuad).SetLink(card.flash.gameObject);
        card.flash.rectTransform.SetAsLastSibling();
    }

    private static void Punch(RectTransform rect, float amount)
    {
        if (rect == null || DOTween.IsTweening(rect)) return;
        rect.DOPunchScale(Vector3.one * amount, 0.25f, 5, 0.5f).SetUpdate(true).SetLink(rect.gameObject);
    }

    private void Sparks(Vector2 center)
    {
        float size = 3f * skin.artScale;
        for (int i = 0; i < 8; i++)
        {
            Image spark = UIFactory.CreateImage("Spark", transform, null, skin.torchLight);
            spark.rectTransform.sizeDelta = Vector2.one * size;
            spark.rectTransform.anchoredPosition = center;
            float angle = i * Mathf.PI / 4f + 0.3f;
            Vector2 direction = new Vector2(Mathf.Cos(angle) * 1.2f, Mathf.Sin(angle));
            spark.rectTransform.DOAnchorPos(center + direction * 150f, 0.2f).SetEase(Ease.OutCubic).SetLink(spark.gameObject);
            spark.DOFade(0f, 0.2f).SetEase(Ease.InQuad).SetLink(spark.gameObject).OnComplete(() => Destroy(spark.gameObject));
        }
    }
}
