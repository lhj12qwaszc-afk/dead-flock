using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadFlock.Cards
{
    /// <summary>카드 종류 (기획 3번).</summary>
    public enum CardKind { Safe, Danger, RareDanger, Special, Heal }   // Heal = 회복 (11/30 추가, 맨 뒤라서 기존 그림 순서 유지)

    /// <summary>한 턴의 진행 단계.</summary>
    public enum Phase
    {
        Targeting,  // 공격자가 카드 5장을 보고 상대를 지목하는 중
        Choosing,   // 지목당한 사람이 카드를 고르거나 거부하는 중
        Speaking,   // 특수 카드: 공격자가 비밀 카드 종류를 주장하는 중 (30초)
        Answering,  // 특수 카드: 지목당한 사람이 진실/거짓을 고르는 중 (15초)
        Resolved,   // 결과가 나옴 → 다음 턴 대기
        GameOver    // 생존자 1명
    }

    public class PlayerState
    {
        public string Id;
        public int Seat;
        public int Hp = CardGame.StartHp;
        public bool VetoUsed;
        public bool Alive => Hp > 0;
    }

    /// <summary>카드를 고르거나 거부했을 때의 결과.</summary>
    public class TurnOutcome
    {
        public int Target;
        public CardKind? Card;          // 거부했으면 null
        public bool Refused;
        public int Damage;
        public bool Eliminated;
        public bool ChallengeStarted;   // 특수 카드 → 진실·거짓 도전으로 넘어감
        public bool? ChallengeWon;      // 도전 결과 (도전이 끝났을 때만)
        public int Healed;              // 회복 카드로 되찾은 체력 (이미 가득이면 0)
        public bool TimedOut;

        /// <summary>탈락 연출 시간 (기획 6번: 일반 3초 / 희귀 5초 / 특수 8초, 거부로 탈락하면 3초).</summary>
        public float ExecutionSeconds => !Eliminated ? 0f : Card switch
        {
            CardKind.RareDanger => 5f,
            CardKind.Special => 8f,
            _ => 3f
        };
    }

    /// <summary>
    /// 카드 도박 규칙 (기획 2·3번과 108~120번).
    /// 화면·네트워크와 상관없는 순수 규칙. 같은 seed와 같은 행동이면 누구 컴퓨터에서든 같은 결과가 나온다.
    ///
    /// 한 턴: 카드 5장 무작위 → 공격자가 5장을 모두 보고 다른 생존자 1명 지목 →
    ///        지목당한 사람은 카드 1장 고르기 또는 거부(게임당 1번, 체력 1칸) → 결과 적용 → 다음 생존자 차례.
    /// 특수 카드: 공격자가 비밀 카드 종류를 보고 "이 카드는 ○○다"라고 주장(30초) →
    ///            지목당한 사람이 진실/거짓 선택(15초). 맞히면 체력 그대로, 틀리거나 시간 초과면 즉사.
    /// </summary>
    public class CardGame
    {
        public const int StartHp = 5;
        public const int HandSize = 5;   // 11/30 테스트 피드백으로 3 → 5
        public const float SpeakSeconds = 30f;
        public const float AnswerSeconds = 15f;

        // 카드 등장 비율 (기획 미정 → 임시 값). 합 100.
        // 11/30 회복 카드 추가 (11/26: 45/32/15/8, 처음: 55/28/12/5)
        public static int WeightSafe = 37, WeightDanger = 32, WeightRare = 15, WeightSpecial = 8, WeightHeal = 12;
        // 회복 카드는 한 판 전체 개수가 정해져 있다: 게임 시작 때 HealMin~HealMax 장 중 무작위 → 다 나오면 더 안 나옴 (11/30)
        public const int HealMin = 2, HealMax = 5;
        /// <summary>이번 판에 아직 나오지 않은 회복 카드 수.</summary>
        public int HealLeft { get; private set; }

        public readonly List<PlayerState> Players;
        public Phase Phase { get; private set; }
        public int Turn { get; private set; }
        public int Attacker { get; private set; }
        public int Target { get; private set; } = -1;
        public CardKind[] Cards { get; } = new CardKind[HandSize];
        public int PickedIndex { get; private set; } = -1;

        // 특수 카드 도전
        public CardKind SecretCard { get; private set; }
        public CardKind? Claim { get; private set; }

        public int AliveCount => Players.Count(p => p.Alive);
        public int Winner => AliveCount == 1 ? Players.FindIndex(p => p.Alive) : -1;

        readonly Random rng;

        public CardGame(IEnumerable<string> ids, int seed)
        {
            Players = ids.Select((id, i) => new PlayerState { Id = id, Seat = i }).ToList();
            if (Players.Count < 2) throw new ArgumentException("플레이어가 2명 이상 필요합니다.");
            rng = new Random(seed);
            HealLeft = rng.Next(HealMin, HealMax + 1);   // 같은 seed라 모든 컴퓨터에서 같은 개수
            Attacker = 0;   // 좌석 순서는 방장이 시작할 때 이미 섞었으므로 1번 자리부터
            Turn = 0;
        }

        /// <summary>새 턴 시작: 카드 5장을 섞어 놓는다.</summary>
        public void BeginTurn()
        {
            Turn++;
            Target = -1; PickedIndex = -1; Claim = null; ShuffledThisTurn = false;
            Deal();
            Phase = Phase.Targeting;
        }

        void Deal()
        {
            // 안전 카드가 하나도 없거나, 위험 계열(위험·희귀 위험)이 하나도 없으면 고르는 재미가 없어서 다시 섞는다.
            int left;
            do
            {
                left = HealLeft;
                for (int i = 0; i < HandSize; i++) Cards[i] = Roll(ref left);
            } while (!Cards.Any(c => c == CardKind.Safe) || !Cards.Any(c => c == CardKind.Danger || c == CardKind.RareDanger));
            HealLeft = left;   // 테이블에 놓인 회복 카드만큼 이번 판 남은 개수가 줄어듦
        }

        CardKind Roll(ref int healLeft)
        {
            int heal = healLeft > 0 ? WeightHeal : 0;   // 이번 판 회복 카드를 다 쓰면 더 안 나옴
            int total = WeightSafe + WeightDanger + WeightRare + WeightSpecial + heal;
            int r = rng.Next(total);
            if ((r -= WeightSafe) < 0) return CardKind.Safe;
            if ((r -= WeightDanger) < 0) return CardKind.Danger;
            if ((r -= WeightRare) < 0) return CardKind.RareDanger;
            if ((r -= WeightSpecial) < 0) return CardKind.Special;
            healLeft--;
            return CardKind.Heal;
        }

        public bool CanTarget(int p) => Phase == Phase.Targeting && p != Attacker && p >= 0 && p < Players.Count && Players[p].Alive;
        public bool CanRefuse => Phase == Phase.Choosing && !Players[Target].VetoUsed;

        /// <summary>지목당한 사람은 고르기 전에 카드를 한 번 섞을 수 있다 (지목될 때마다 1번, 11/30 추가). 공격자는 섞인 뒤에도 앞면을 본다.</summary>
        public bool ShuffledThisTurn { get; private set; }
        public bool CanShuffle => Phase == Phase.Choosing && !ShuffledThisTurn;
        public void Shuffle()
        {
            if (!CanShuffle) throw new InvalidOperationException("지금은 카드를 섞을 수 없습니다.");
            for (int i = HandSize - 1; i > 0; i--) { int j = rng.Next(i + 1); (Cards[i], Cards[j]) = (Cards[j], Cards[i]); }
            ShuffledThisTurn = true;
        }

        public void ChooseTarget(int p)
        {
            if (!CanTarget(p)) throw new InvalidOperationException("지목할 수 없는 상대입니다.");
            Target = p;
            Phase = Phase.Choosing;
        }

        /// <summary>지목당한 사람이 카드를 고른다.</summary>
        public TurnOutcome Pick(int index)
        {
            if (Phase != Phase.Choosing || index < 0 || index >= HandSize) throw new InvalidOperationException("지금은 카드를 고를 수 없습니다.");
            PickedIndex = index;
            var card = Cards[index];
            var o = new TurnOutcome { Target = Target, Card = card };
            switch (card)
            {
                case CardKind.Danger: Hurt(o, 1); break;
                case CardKind.RareDanger: Hurt(o, 2); break;
                case CardKind.Heal:   // 회복: 체력 +1, 최대 5칸 (11/30 추가)
                    o.Healed = Math.Min(1, StartHp - Players[Target].Hp);
                    Players[Target].Hp += o.Healed;
                    break;
                case CardKind.Special:
                    // 비밀 카드: 공격자에게만 종류(안전/위험/특수)가 보인다 (기획 112번)
                    SecretCard = rng.Next(3) switch { 0 => CardKind.Safe, 1 => CardKind.Danger, _ => CardKind.Special };
                    o.ChallengeStarted = true;
                    Phase = Phase.Speaking;
                    return o;
            }
            Phase = AliveCount <= 1 ? Phase.GameOver : Phase.Resolved;
            return o;
        }

        /// <summary>선택 거부: 게임당 1번, 체력 1칸 (기획 2번 7항).</summary>
        public TurnOutcome Refuse()
        {
            if (!CanRefuse) throw new InvalidOperationException("거부권을 쓸 수 없습니다.");
            Players[Target].VetoUsed = true;
            var o = new TurnOutcome { Target = Target, Refused = true };
            Hurt(o, 1);
            Phase = AliveCount <= 1 ? Phase.GameOver : Phase.Resolved;
            return o;
        }

        /// <summary>특수 카드: 공격자가 "이 카드는 ○○다"라고 주장할 종류를 고른다 (발언 중엔 바꿀 수 있음).</summary>
        public void SetClaim(CardKind kind)
        {
            if (Phase != Phase.Speaking) throw new InvalidOperationException("지금은 주장할 수 없습니다.");
            if (kind == CardKind.RareDanger) kind = CardKind.Danger; // 비밀 카드는 안전/위험/특수 세 가지뿐
            Claim = kind;
        }

        /// <summary>발언 종료 (버튼 또는 30초 초과). 주장을 안 골랐으면 무작위로 정해진다.</summary>
        public void EndSpeaking()
        {
            if (Phase != Phase.Speaking) return;
            if (Claim == null) Claim = rng.Next(3) switch { 0 => CardKind.Safe, 1 => CardKind.Danger, _ => CardKind.Special };
            Phase = Phase.Answering;
        }

        /// <summary>주장이 사실인지 (판정 기준, 기획 114번).</summary>
        public bool ClaimIsTrue => Claim == SecretCard;

        /// <summary>지목당한 사람의 답. saysTrue=null이면 15초 시간 초과 → 오답 (기획 117번).</summary>
        public TurnOutcome Answer(bool? saysTrue)
        {
            if (Phase != Phase.Answering) throw new InvalidOperationException("지금은 답할 수 없습니다.");
            var o = new TurnOutcome { Target = Target, Card = CardKind.Special, TimedOut = saysTrue == null };
            bool correct = saysTrue.HasValue && saysTrue.Value == ClaimIsTrue;
            o.ChallengeWon = correct;
            if (!correct)
            {
                o.Damage = Players[Target].Hp;
                Players[Target].Hp = 0;
                o.Eliminated = true;
            }
            Phase = AliveCount <= 1 ? Phase.GameOver : Phase.Resolved;
            return o;
        }

        void Hurt(TurnOutcome o, int dmg)
        {
            var p = Players[Target];
            o.Damage = Math.Min(dmg, p.Hp);
            p.Hp -= o.Damage;
            o.Eliminated = !p.Alive;
        }

        /// <summary>
        /// 게임 중 나간 플레이어: 바로 탈락. 이번 턴의 공격자나 지목당한 사람이었으면 이번 턴은 없던 일로 하고
        /// 다음 턴으로 넘어간다 (반환값 true). 모든 컴퓨터에서 같은 순서로 불러야 결과가 같다.
        /// </summary>
        public bool Forfeit(int p)
        {
            if (p < 0 || p >= Players.Count || !Players[p].Alive || Phase == Phase.GameOver) return false;
            bool involved = Phase != Phase.Resolved && (p == Attacker || p == Target);
            Players[p].Hp = 0;
            if (AliveCount <= 1) { Phase = Phase.GameOver; return true; }
            if (involved) NextTurn();
            return involved;
        }

        /// <summary>다음 생존자에게 차례를 넘긴다.</summary>
        public void NextTurn()
        {
            if (Phase == Phase.GameOver) return;
            int n = Players.Count;
            for (int k = 1; k <= n; k++)
            {
                int i = (Attacker + k) % n;
                if (Players[i].Alive) { Attacker = i; break; }
            }
            BeginTurn();
        }
    }
}
