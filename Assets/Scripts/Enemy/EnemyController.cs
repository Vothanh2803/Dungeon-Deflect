using UnityEngine;

[RequireComponent(typeof(EnemyAttackController), typeof(Health))]
public class EnemyController : MonoBehaviour
{
    [SerializeField] private EnemyAttackController enemyAttackController;
    [SerializeField] private Health enemyHealth;
    [Tooltip("Optional (Posture, 18/10). Without it the old rule applies: every charged deflect of a Heavy ticked " +
             "\"Can Counter\" opens the Counter.")]
    [SerializeField] private EnemyPosture enemyPosture;
    [Tooltip("Optional (Gate Warden). Needed by combo steps whose AttackData has Raises Shield.")]
    [SerializeField] private EnemyShield enemyShield;
    [Tooltip("Attack spot of this enemy = CombatStage Enemy Attack X + this (world units, + = further from the player). " +
             "Enemies differ in body size and reach: the values put every body front at the same distance from the " +
             "player (Dark Knight 0, the spot tuned in the scene).")]
    [SerializeField] private float attackOffsetX;
    [Tooltip("Enemy intent (27/10): top-centre of the head in the idle frame, from the body sprite's pivot, in its local "
             + "units. Measured from the idle sprite by Tools > Project D > Advanced > 18 (0, 0 = not measured).")]
    [SerializeField] private Vector2 headOffset;

    public EnemyAttackController EnemyAttackController => enemyAttackController;
    public Health EnemyHealth => enemyHealth;
    public float AttackOffsetX => attackOffsetX;

    // The body: the SpriteRenderer on this object, else the first one under it.
    public SpriteRenderer BodySprite
    {
        get
        {
            SpriteRenderer sprite = GetComponent<SpriteRenderer>();
            if (sprite == null) sprite = GetComponentInChildren<SpriteRenderer>();
            return sprite;
        }
    }

    // World point on top of the head (EnemyIntentView, the chain's aim point). False when it can't be found.
    // 08/12: a prefab whose head was never measured (Village / Training enemies) measures it once at run time from the
    // body sprite's TIGHT mesh (its vertices hug the opaque pixels): the highest vertex, x = the middle of the vertices
    // in the top 6 px. First asked at the Player turn start (idle frame), then kept.
    public bool TryGetHeadPoint(out Vector3 point)
    {
        point = default;
        SpriteRenderer sprite = BodySprite;
        if (sprite == null) return false;
        Vector2 offset = headOffset;
        if (offset == Vector2.zero)
        {
            if (!hasMeasuredHead) hasMeasuredHead = TryMeasureTightHead(sprite, out measuredHead);
            if (!hasMeasuredHead) return false;
            offset = measuredHead;
        }
        point = sprite.transform.TransformPoint(new Vector3(sprite.flipX ? -offset.x : offset.x, offset.y, 0f));
        return true;
    }

    private bool hasMeasuredHead;
    private Vector2 measuredHead;

    private static bool TryMeasureTightHead(SpriteRenderer body, out Vector2 offset)
    {
        offset = Vector2.zero;
        if (body.sprite == null) return false;
        Vector2[] vertices = body.sprite.vertices;   // local units, from the pivot (flipX is applied by the caller)
        if (vertices == null || vertices.Length == 0) return false;
        float top = float.MinValue;
        foreach (Vector2 vertex in vertices) top = Mathf.Max(top, vertex.y);
        float band = 6f / body.sprite.pixelsPerUnit;
        float minX = float.MaxValue, maxX = float.MinValue;
        foreach (Vector2 vertex in vertices)
        {
            if (vertex.y < top - band) continue;
            minX = Mathf.Min(minX, vertex.x);
            maxX = Mathf.Max(maxX, vertex.x);
        }
        offset = new Vector2((minX + maxX) * 0.5f, top);
        return offset != Vector2.zero;
    }
    public EnemyPosture EnemyPosture
    {
        get
        {
            if (enemyPosture == null) enemyPosture = GetComponent<EnemyPosture>();
            return enemyPosture;
        }
    }
    public EnemyShield EnemyShield   // null for enemies without a shield
    {
        get
        {
            if (enemyShield == null) enemyShield = GetComponent<EnemyShield>();
            return enemyShield;
        }
    }

    void Awake()
    {
        if (enemyAttackController == null) enemyAttackController = GetComponent<EnemyAttackController>();
        if (enemyHealth == null) enemyHealth = GetComponent<Health>();

        EnemyTurnManager enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurnManager == null) {
            Debug.LogError($"EnemyController on {gameObject.name} can't find EnemyTurnManager", this);
            return;
        }
        
        enemyTurnManager.SignIn(this);
    }
}
