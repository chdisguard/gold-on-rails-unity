using System;
using System.Collections.Generic;
using System.Linq;

namespace GoldOnRails {
[Serializable] public class Station { public string name; public int ante,dealerGold,minimum,step,accessoryBasePrice; }
[Serializable] public class Item { public string id,name,description; public string[] ranks; public int priceTier; }
[Serializable] public class Portrait { public string name; public float width,height,floor; }
[Serializable] public class RulesData { public Station[] stations; public Item[] items,packs; public Portrait[] portraits; }
public enum Phase { Ready, Playing, Resolved, Crushing, Shop, Lost, Won }
public sealed class Card {
    public readonly string rank,suit;
    public Card(string rank,string suit) { this.rank=rank;this.suit=suit; }
    public override string ToString()=>rank+" "+suit;
}
public sealed class Hand {
    public List<Card> cards; public int wager,risk; public bool split;
    public Hand(int wager,int risk,bool split,params Card[] cards) {
        this.wager=wager;this.risk=risk;this.split=split;this.cards=cards.ToList();
    }
}
public sealed class Offer { public Item item; public int price; public bool purchased; }
public sealed class Rules {
    public static readonly string[] Ranks={"A","2","3","4","5","6","7","8","9","10","J","Q","K"}, Suits={"♠","♥","♣","♦"};
    public readonly RulesData data;
    readonly Random rng;
    readonly List<Card> extras=new List<Card>();
    public List<Card> shoe=new List<Card>(), dealer=new List<Card>();
    public List<Hand> hands=new List<Hand>();
    public readonly List<Item> items=new List<Item>();
    public readonly List<Offer> offers=new List<Offer>();
    public int index,wallet=100,bank,bet,active,net,crushed,round;
    public bool shieldUsed,shieldArmed,leverUsed;
    bool defeatedBeforeLever;
    public Phase phase;
    public string reason="";
    public Station Station=>data.stations[index];
    public int NextCost=>index+1<data.stations.Length ? data.stations[index+1].ante+data.stations[index+1].minimum : 0;
    public Rules(RulesData data,int? seed=null){this.data=data;rng=seed.HasValue?new Random(seed.Value):new Random();Start();}
    public bool Has(string id)=>items.Any(x=>x.id==id);
    void Shuffle<T>(IList<T> xs){for(int i=xs.Count-1;i>0;i--){int j=rng.Next(i+1);T temp=xs[i];xs[i]=xs[j];xs[j]=temp;}}
    void NewShoe(){shoe=Suits.SelectMany(s=>Ranks.Select(r=>new Card(r,s))).Concat(extras.Select(c=>new Card(c.rank,c.suit))).ToList();Shuffle(shoe);}
    void Start(){var s=Station;wallet-=s.ante;bank=s.dealerGold+s.ante;bet=s.minimum;active=0;net=0;dealer.Clear();hands.Clear();phase=Phase.Ready;shieldUsed=shieldArmed=leverUsed=false;reason="";NewShoe();}
    Card Draw(){if(shoe.Count==0)NewShoe();int last=shoe.Count-1;var c=shoe[last];shoe.RemoveAt(last);return c;}
    public static int Score(IEnumerable<Card> cards,bool kings=false,int limit=21){
        int total=0,aces=0;
        foreach(var c in cards) if(c.rank=="A"||(kings&&c.rank=="K")){total++;aces++;}else total+=int.TryParse(c.rank,out int n)?n:10;
        return aces>0&&total+10<=limit?total+10:total;
    }
    static bool Natural(List<Card> cards,bool kings=false)=>cards.Count==2&&Score(cards,kings)==21;
    public int Limit=>Has("limit")?23:21;
    public int PlayerScore(Hand h)=>Score(h.cards,Has("kings"),Limit);
    public bool CanBet=>(phase==Phase.Ready||phase==Phase.Resolved)&&wallet>=Station.minimum&&bank>0;
    public bool CanLever=>phase==Phase.Ready||phase==Phase.Resolved||(phase==Phase.Lost&&!leverUsed);
    public bool LeverEndsRun=>phase==Phase.Lost||wallet<NextCost;
    public int Available=>wallet-hands.Sum(h=>h.risk);
    public Hand Current=>hands[active];
    public bool CanDouble=>phase==Phase.Playing&&Current.cards.Count==2&&Available>=Current.wager;
    public bool CanSplit=>phase==Phase.Playing&&hands.Count==1&&Current.cards.Count==2&&Current.cards[0].rank==Current.cards[1].rank&&(Has("split")||Available>=Current.wager);
    void ClampBet(){bet=Math.Max(Station.minimum,Math.Min(bet,wallet));}
    public void ChangeBet(int direction){if(CanBet){bet+=direction*Station.step;ClampBet();}}
    public void Deal(){
        if(!CanBet||bet>wallet)return;
        if(shoe.Count<32)NewShoe();
        var p1=Draw();var d1=Draw();var p2=Draw();var d2=Draw();
        hands.Clear();hands.Add(new Hand(bet,bet,false,p1,p2));dealer.Clear();dealer.AddRange(new[]{d1,d2});active=0;phase=Phase.Playing;
        if(Natural(dealer)||Natural(Current.cards,Has("kings"))) Resolve();
    }
    void Advance(){if(active+1<hands.Count)active++;else Resolve();}
    public void Hit(){if(phase!=Phase.Playing)return;Current.cards.Add(Draw());if(PlayerScore(Current)>=Limit)Advance();}
    public void Stand(){if(phase==Phase.Playing)Advance();}
    public void Double(){if(!CanDouble)return;Current.risk+=Current.wager;Current.wager*=2;Current.cards.Add(Draw());Advance();}
    public void Split(){
        if(!CanSplit)return;var h=Current;hands.Clear();
        hands.Add(new Hand(h.wager,h.risk,true,h.cards[0],Draw()));
        hands.Add(new Hand(h.wager,Has("split")?0:h.wager,true,h.cards[1],Draw()));
    }
    public bool CanShield=>Has("shield")&&!shieldUsed&&(phase==Phase.Ready||phase==Phase.Resolved||phase==Phase.Playing);
    public void Shield(){if(CanShield)shieldArmed=!shieldArmed;}
    void Resolve(){
        bool kings=Has("kings"), dealerNatural=Natural(dealer);
        if(!dealerNatural&&!hands.All(h=>PlayerScore(h)>Limit)&&!hands.All(h=>!h.split&&Natural(h.cards,kings)))
            while(Score(dealer)<17)dealer.Add(Draw());
        int dealerTotal=Score(dealer),lost=0,won=0;
        foreach(var h in hands){
            int total=PlayerScore(h);bool natural=!h.split&&Natural(h.cards,kings);
            bool loss=total>Limit||(dealerNatural&&!natural);
            if(!loss&&!dealerNatural&&(natural||dealerTotal>21||total>dealerTotal)){
                double multiplier=natural?(Has("natural")?2:1.5):(Has("bonus")?1.5:1);
                won+=(int)Math.Floor(h.wager*multiplier);continue;
            }
            if(!loss&&((natural&&dealerNatural)||total==dealerTotal))continue;
            if(shieldArmed&&h.risk>0){shieldArmed=false;shieldUsed=true;}else lost+=h.risk;
        }
        net=Math.Min(bank+lost,won)-lost;
        wallet+=net;bank-=net;round++;
        phase=wallet<Station.minimum?Phase.Lost:Phase.Resolved;
        if(phase==Phase.Lost)reason="Минимальная ставка — "+Station.minimum+". Твой баланс — "+wallet+".";
        ClampBet();
    }
    public bool BeginLever(){
        if(!CanLever)return false;defeatedBeforeLever=phase==Phase.Lost;leverUsed=true;crushed=bank;phase=Phase.Crushing;return true;
    }
    public void FinishLever(){
        bank=0;offers.Clear();
        if(defeatedBeforeLever){phase=Phase.Lost;return;}
        if(index==data.stations.Length-1){phase=Phase.Won;return;}
        if(wallet<NextCost){phase=Phase.Lost;reason="Взнос и минимальная ставка стоят "+NextCost+".";return;}
        var unowned=data.items.Where(i=>!Has(i.id)).ToList();if(index!=0)Shuffle(unowned);
        int basis=Station.accessoryBasePrice,step=Math.Max(2,Round(basis*.08)),spread=Math.Max(1,Round(basis*.035));
        foreach(var item in unowned.Take(3))offers.Add(new Offer{item=item,price=basis+item.priceTier*step+rng.Next(-spread,spread+1)});
        var ascending=offers.OrderBy(o=>o.price).ThenBy(o=>o.item.priceTier).ToArray();
        for(int i=1;i<ascending.Length;i++)ascending[i].price=Math.Max(ascending[i].price,ascending[i-1].price+1);
        int discount=Math.Max(0,(int)Math.Ceiling((ascending.Take(2).Sum(o=>o.price)-2*basis)/2.0));
        foreach(var o in offers)o.price-=discount;
        offers.Add(new Offer{item=data.packs[index%data.packs.Length],price=(int)Math.Ceiling(basis*.55)});phase=Phase.Shop;
    }
    static int Round(double n)=>(int)Math.Floor(n+.5);
    public bool CanBuy(Offer o)=>phase==Phase.Shop&&!o.purchased&&wallet-o.price>=NextCost&&(o.item.ranks?.Length>0||items.Count<4);
    public void Buy(Offer o){if(!CanBuy(o))return;wallet-=o.price;o.purchased=true;if(o.item.ranks?.Length>0)extras.AddRange(o.item.ranks.Select((r,i)=>new Card(r,Suits[i])));else items.Add(o.item);}
    public void Discard(Item item){if(phase==Phase.Shop)items.Remove(item);}
    public void Next(){if(phase==Phase.Shop){index++;Start();}}
}
}
