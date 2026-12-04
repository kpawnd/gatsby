using System.Collections.Generic;
using UnityEngine;

namespace Gatsby
{
    internal sealed class ParryObjective
    {
        private Level level;
        private DicePalaceFlyingMemoryLevelGameManager memory;
        private ChessBishopLevelCandle[] candles;
        private ChessRookLevelRook rook;
        private DicePalaceMainLevelGameManager diceBoard;
        private int diceId;
        private float diceSeenAt;
        private static readonly int spinOne = Animator.StringToHash("SpinOne"), spinTwo = Animator.StringToHash("SpinTwo"),
            spinThree = Animator.StringToHash("SpinThree"), reverseOne = Animator.StringToHash("OneReverse"),
            reverseTwo = Animator.StringToHash("TwoReverse"), reverseThree = Animator.StringToHash("ThreeReverse");
        private readonly Box candleGoal = new Box();
        private readonly Dictionary<DicePalaceFlyingMemoryLevelCard, DicePalaceFlyingMemoryLevelCard.Card> revealed =
            new Dictionary<DicePalaceFlyingMemoryLevelCard, DicePalaceFlyingMemoryLevelCard.Card>();

        public void Reset()
        {
            level = null;
            memory = null;
            candles = null;
            rook = null;
            diceBoard = null;
            diceId = 0;
            revealed.Clear();
        }

        public Box Select(World w)
        {
            if (Session.Off("parryobjective")) return null;
            if (w.level is DicePalaceMainLevel)
                return w.all.Find(e => ActivePink(w, e) && e.col.GetComponent<DicePalaceMainLevelDice>() != null);
            if (w.level is DicePalaceFlyingMemoryLevel) return MemoryCard(w);
            if (!(w.level is ChessLevel)) return null;
            if (w.level is ChessBishopLevel)
            {
                Box candle = LitCandle(w);
                if (candle != null) return candle;
            }

            Box best = null;
            float distance = float.PositiveInfinity;
            foreach (Box box in w.all)
                if (ActivePink(w, box) &&
                    (!(w.level is ChessQueenLevel) || !box.Has(Kind.Projectile)) &&
                    (!(w.level is ChessKnightLevel) || Session.Off("knightwindow") || KnightOpen(box)))
                    PreferCloser(w.me, box, ref best, ref distance);
            return best;
        }

        private static bool ActivePink(World w, Box box) => box.col != null && box.Has(Kind.Pink) &&
            !box.arming && !box.ghost && (!box.Has(Kind.Hazard) || w.hazards.Contains(box));

        public bool DiceParryReady(World w, Box goal, int contactTick)
        {
            if (Session.Off("diceroute") || !(w.level is DicePalaceMainLevel) || goal == null || goal.col == null) return true;
            var dice = goal.col.GetComponent<DicePalaceMainLevelDice>();
            if (dice == null) return true;
            if (level != w.level)
            {
                Reset();
                level = w.level;
                diceBoard = Object.FindObjectOfType<DicePalaceMainLevelGameManager>();
            }
            if (diceBoard == null) return true;
            int id = dice.GetInstanceID();
            if (diceId != id)
            {
                diceId = id;
                diceSeenAt = w.time;
            }
            if (w.time - diceSeenAt > 12f) return true;

            var spaces = Exact.Get<DicePalaceMainLevelGameManager.BoardSpaces[]>(diceBoard, "allBoardSpaces");
            if (spaces == null || spaces.Length == 0) return true;
            Animator animator = dice.GetComponent<Animator>();
            if (animator == null) return true;
            AnimatorStateInfo animation = animator.GetCurrentAnimatorStateInfo(0);
            int state = animation.shortNameHash;
            bool reverse = state == reverseOne || state == reverseTwo || state == reverseThree;
            int face = state == spinOne || state == reverseOne ? 1 :
                state == spinTwo || state == reverseTwo ? 2 :
                state == spinThree || state == reverseThree ? 3 : 0;
            if (face == 0) return false;
            float rate = animation.speed * animation.speedMultiplier * animator.speed;
            if (animation.length > 0f && rate > 0f)
            {
                float progress = Mathf.Repeat(animation.normalizedTime, 1f);
                int advances = Mathf.FloorToInt(progress + (contactTick + 1) * Sim.Tick * rate / animation.length);
                face = (face - 1 + (reverse ? 2 : 1) * advances) % 3 + 1;
            }
            int tile = DicePalaceMainLevelGameInfo.PLAYER_SPACES_MOVED;
            if (tile < 0 || tile > spaces.Length) return true;
            var cost = new int[spaces.Length + 4];
            for (int from = spaces.Length; from >= tile; from--)
                cost[from] = Mathf.Min(TileCost(spaces, from + 1) + cost[from + 1],
                    TileCost(spaces, from + 2) + cost[from + 2],
                    TileCost(spaces, from + 3) + cost[from + 3]);
            int destination = tile + face;
            return TileCost(spaces, destination) + cost[destination] <= cost[tile];
        }

        private static int TileCost(DicePalaceMainLevelGameManager.BoardSpaces[] spaces, int tile)
        {
            if (tile > spaces.Length) return 0;
            switch (spaces[tile - 1])
            {
                case DicePalaceMainLevelGameManager.BoardSpaces.FreeSpace: return 0;
                case DicePalaceMainLevelGameManager.BoardSpaces.StartOver: return 1000;
                case DicePalaceMainLevelGameManager.BoardSpaces.Chips:
                case DicePalaceMainLevelGameManager.BoardSpaces.Cigar:
                case DicePalaceMainLevelGameManager.BoardSpaces.Roulette:
                case DicePalaceMainLevelGameManager.BoardSpaces.Rabbit:
                    return 24;
                default:
                    return 10;
            }
        }

        private static bool KnightOpen(Box box)
        {
            var knight = box.col != null ? box.col.GetComponentInParent<ChessKnightLevelKnight>() : null;
            if (knight == null) return false;
            if (knight.state == ChessKnightLevelKnight.State.Idle || knight.state == ChessKnightLevelKnight.State.Taunt)
                return true;
            Animator animator = knight.GetComponent<Animator>();
            if (animator == null) return false;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            return state.IsName("Recovery") || state.IsName("RecoveryHold") || state.IsName("RegularAttack.RecoveryHold") ||
                   state.IsName("DashAttack.Recovery") || state.IsName("MoonAttack.Recovery");
        }

        private Box LitCandle(World w)
        {
            if (level != w.level)
            {
                Reset();
                level = w.level;
                candles = UnityEngine.Object.FindObjectsOfType<ChessBishopLevelCandle>();
            }
            float distance = float.PositiveInfinity;
            foreach (ChessBishopLevelCandle candle in candles)
            {
                if (candle == null || !candle.isLit) continue;
                Transform root = Exact.Get<Transform>(candle, "blowoutRoot");
                if (root == null) continue;
                Vector3 position = root.position;
                float dx = position.x - w.me.x, dy = position.y - w.me.y;
                float square = dx * dx + dy * dy;
                if (square >= distance) continue;
                distance = square;
                candleGoal.x = position.x;
                candleGoal.y = position.y;
            }
            return float.IsPositiveInfinity(distance) ? null : candleGoal;
        }

        internal Vector2 RookApproach(World w, Box goal, Vector2 interception)
        {
            var fallback = new Vector2(-50f, -40f);
            if (level != w.level)
            {
                Reset();
                level = w.level;
                rook = UnityEngine.Object.FindObjectOfType<ChessRookLevelRook>();
            }
            var rookCollider = rook != null ? rook.GetComponent<Collider2D>() : null;
            var head = goal.col != null ? goal.col.GetComponentInParent<ChessRookLevelPinkCannonBall>() : null;
            if (head == null || rookCollider == null || !rookCollider.enabled) return fallback;
            var p = Exact.Get<LevelProperties.ChessRook.PinkCannonBall>(head, "properties");
            if (p == null || p.pinkReactionGravity >= 0f) return fallback;
            Bounds bounds = rookCollider.bounds;
            Vector2 ball = (Vector2)head.transform.position + interception - new Vector2(goal.x, goal.y);
            if (ball.x >= bounds.center.x) return fallback;

            Vector2 best = fallback;
            float cost = float.PositiveInfinity;
            for (int angle = 190; angle <= 260; angle += 5)
            {
                float mix = Mathf.InverseLerp(270f + p.goodQuadrantClemencyBottom, 180f, angle);
                float apex = p.bounceUpApexHeight + p.heightAddition.GetFloatAt(1f - mix);
                float range = p.bounceUpTargetDist + p.distanceAddition.GetFloatAt(mix);
                if (apex <= 0f || range <= 0f) continue;
                float gravity = -p.pinkReactionGravity;
                float rise = Mathf.Sqrt(2f * gravity * apex);
                float duration = rise / gravity + Mathf.Sqrt(2f * Mathf.Abs(ball.y + apex) / gravity);
                float crossing = (bounds.center.x - ball.x) * duration / range;
                float y = ball.y + rise * crossing - 0.5f * gravity * crossing * crossing;
                Vector2 offset = MathUtils.AngleToDirection(angle) * 60f;
                float miss = Mathf.Abs(y - bounds.center.y) + 0.05f * Vector2.Distance(ball + offset, new Vector2(w.me.x, w.me.y));
                if (miss >= cost) continue;
                cost = miss;
                best = offset + ball - interception;
            }
            return best;
        }

        private Box MemoryCard(World w)
        {
            if (level != w.level)
            {
                Reset();
                level = w.level;
                memory = UnityEngine.Object.FindObjectOfType<DicePalaceFlyingMemoryLevelGameManager>();
            }
            if (memory == null) return null;
            var cards = Exact.Get<DicePalaceFlyingMemoryLevelCard[,]>(memory, "cards");
            if (cards == null) return null;
            DicePalaceFlyingMemoryLevelCard flipped = null;
            foreach (DicePalaceFlyingMemoryLevelCard card in cards)
            {
                if (card == null || !card.flippedUp) continue;
                revealed[card] = card.card;
                if (!card.permanentlyFlipped) flipped = card;
            }

            Box best = null;
            float distance = float.PositiveInfinity;
            foreach (Box box in w.all)
            {
                var card = ActivePink(w, box) ? box.col.GetComponent<DicePalaceFlyingMemoryLevelCard>() : null;
                if (card == null || card.flippedUp || card.permanentlyFlipped) continue;
                if (flipped != null && revealed.TryGetValue(card, out var face))
                {
                    if (face == flipped.card) return box;
                    continue;
                }
                PreferCloser(w.me, box, ref best, ref distance);
            }
            return best;
        }

        private static void PreferCloser(Me me, Box box, ref Box best, ref float distance)
        {
            float dx = box.x - me.x, dy = box.y - me.y;
            float square = dx * dx + dy * dy;
            if (square >= distance) return;
            best = box;
            distance = square;
        }
    }
}
