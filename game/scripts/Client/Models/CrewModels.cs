using System.Collections.Generic;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Audio;

namespace NightArtillery.Client.Models;

/// <summary>
/// The first visible soldier handles ammunition even when the crew shrinks mid-cycle.
/// The second works the rammer on the howitzer. Other posts are independent of the loader.
/// </summary>
public partial class CrewView : Node3D
{
    private readonly List<Soldier> _men = new();
    private Color _team;
    private PlayerLook _look;
    private WeaponId _weapon = (WeaponId)(-1);
    private float _sinceShot = 99, _work = 1, _lastProgress, _boost, _boostTime;
    private MeshInstance3D _round = null!, _block = null!, _charge = null!, _rod = null!, _case = null!, _cord = null!;
    private Node3D? _equipment;
    internal bool BothHands { get; private set; }
    internal bool Gripped { get; private set; }
    private bool _fired;
    public bool AtWheels { get; private set; }
    public float Feed { get; private set; }
    public int Taken { get; private set; }
    internal MeshInstance3D Spent => _case;
    internal MeshInstance3D Rod => _rod;
    internal MeshInstance3D Charge => _charge;
    internal MeshInstance3D Round => _round;
    internal IReadOnlyList<Soldier> Men => _men;
    public static CrewView Create(Color team, PlayerLook look = default) => new() { Name = "Crew", _team = team, _look = look };
    public static int RoundsPerShot(WeaponId w) => Balance.Weapon(w).ShellCount;
    private static float Part(float u, float from, float to) => Mathf.SmoothStep(0,1,Mathf.Clamp((u-from)/(to-from),0,1));

    public void OnShot()
    {
        _sinceShot = 0;
        _work = _lastProgress = _boost = _boostTime = 0;
        _fired = true;
    }

    private void Equip(WeaponId id)
    {
        _equipment?.QueueFree();
        AddChild(_equipment = new Node3D());
        _weapon = id;
        MeshInstance3D Add(string name, Mesh mesh)
        {
            var prop = new MeshInstance3D { Name = name, Mesh = mesh };
            _equipment.AddChild(prop);
            return prop;
        }
        _round = Add("LiveRound",RoundMesh(id));
        if (id != WeaponId.Howitzer152) return;
        var block = new MeshBuilder();
        block.Box("steel",Vector3.Zero,new(.46f,.48f,.12f),bottom:true);
        block.Box("metal_dark",new(0,0,.07f),new(.33f,.34f,.04f),bottom:true);
        block.Tube("brass",new(-.18f,0,.1f),new(.36f,0,.1f),.034f,.034f,10);
        _block = Add("SlidingBlock",block.Build(Materials.All));
        var rod = new MeshBuilder();
        rod.Tube("wood_dark",Vector3.Zero,new(0,0,1.48f),.034f,.034f,10);
        rod.Tube("steel",Vector3.Zero,new(0,0,.13f),.105f,.105f,14);
        foreach (float z in new[]{.21f,.76f,1.43f})
            rod.Tube("brass",new(0,0,z),new(0,0,z+.04f),.04f,.04f,10);
        _rod = Add("Rammer",rod.Build(Materials.All));
        var brass = new MeshBuilder();
        brass.Tube("brass",new(0,0,.23f),new(0,0,-.23f),.126f,.11f,18);
        brass.Tube("brass",new(0,0,.24f),new(0,0,.21f),.14f,.14f,18);
        brass.Tube("metal_dark",new(0,0,-.23f),new(0,0,-.235f),.096f,.096f,18);
        _case = Add("SpentCase",brass.Build(Materials.All));
        _charge = Add("Charge",_case.Mesh);
        var rack = new MeshBuilder();
        foreach (float z in new[]{1.85f,2.13f,3.15f})
        {
            rack.Tube("metal_dark",new(-.16f,0,z),new(-.16f,.68f,z),.033f,.033f,8);
            rack.Box("metal",new(-.16f,.024f,z),new(.25f,.048f,.18f),bottom:true);
            rack.Box("steel",new(-.07f,.682f,z),new(.51f,.044f,.058f),bottom:true);
        }
        Add("LoadingRack",rack.Build(Materials.All));
        var chute = new MeshBuilder();
        chute.Box("metal_dark",new(.084f,.334f,1.99f),new(.31f,.668f,.56f),bottom:true);
        chute.Box("steel",new(.084f,.666f,1.99f),new(.34f,.046f,.59f),bottom:true);
        Add("ChargeLift",chute.Build(Materials.All));
        var line = new MeshBuilder();
        line.Tube("wood_dark",Vector3.Zero,Vector3.Forward,.014f,.014f,6);
        _cord = Add("Lanyard",line.Build(Materials.All));
    }

    public void Tick(WeaponRig rig, int count, float reload, float dt, bool supplied, float duration)
    {
        bool changed = _weapon != rig.Weapon;
        if (changed)
        {
            Equip(rig.Weapon);
            _fired = _sinceShot == 0;
        }
        _sinceShot += dt;
        float old = _work;
        // A drill success advances the game timer instantly. Pay out that advance
        // over a short beat, finishing before the next mark even at maximum upgrades.
        float advance = reload-_lastProgress;
        float rate = dt / Mathf.Max(.001f,duration);
        if (changed || (advance < -.5f) || reload >= 1)
        {
            _work = reload;
            _boost = _boostTime = 0;
        }
        else
        {
            if (advance > rate+.06f)
            {
                _boost = Mathf.Max(0,reload-old-rate);
                _boostTime = Mathf.Min(.62f,duration*Mathf.Min(.115f,1-reload));
            }
            float catchup = _boost * Mathf.Min(1,dt/Mathf.Max(_boostTime,.0001f));
            _boost -= catchup;
            _boostTime -= dt;
            _work = Mathf.Max(old,Mathf.Min(reload,old+rate+catchup+dt*.015f));
        }
        _lastProgress = reload;
        bool active = supplied && count > 0;
        float p = active ? _work : 1;
        bool rocket = _weapon == WeaponId.RocketLauncher;
        bool gun = _weapon == WeaponId.Howitzer152;
        bool mortar = !rocket && !gun;
        var spec = Balance.Weapon(_weapon);
        float salvo = rocket ? (float)spec.SalvoInterval*(spec.ShellCount-1)/duration : 0;
        float begin = rocket ? salvo+.065f : 0;
        float service = Part(p,salvo,rocket ? begin : .12f) - Part(p,rocket ? .94f : .87f,1);
        rig.Service(service);
        Rotation = rocket ? Vector3.Zero : rig.Yaw.Rotation;
        count = Mathf.Clamp(count,0,4);
        AtWheels = count > 0 && _sinceShot >= .35f && (count > 1 || p >= .8f || !active);
        if (AtWheels) rig.TurnWheels(dt);
        while (_men.Count < count)
        {
            var man = Soldier.Create(_team,Outfit.Gunner,_men.Count*1.9f,_look);
            AddChild(man);
            man.SetProcess(false);
            _men.Add(man);
        }
        while (_men.Count > count)
        {
            _men[^1].QueueFree();
            _men.RemoveAt(_men.Count-1);
        }
        BothHands = Gripped = _round.Visible = false;
        int rounds = RoundsPerShot(_weapon);
        float Cycle(float value) => Mathf.Clamp((value-begin)/(rocket ? .93f-begin : 1)*rounds,0,rounds);
        float total = Cycle(p);
        int n = Mathf.Min((int)total,rounds-1);
        float u = total-n;
        float pickup = rocket ? .15f : .25f;
        Taken = active ? n + (u >= pickup ? 1 : 0) : 0;
        Feed = u < pickup ? 1 : Part(u,pickup+.125f,pickup+.2f);
        void Cue(float at, string sound, float db)
        {
            if (active && !changed && Cycle(old) < n+at && total >= n+at)
                Sfx.At(this,sound,GlobalPosition,7,db,maxDistance:55);
        }
        Cue(pickup,SoundBank.DryClick,-7);
        Cue(gun ? .55f : rocket ? .71f : .75f,SoundBank.Load,-5);
        if (gun)
        {
            Cue(.155f,SoundBank.Load,-7);
            Cue(.635f,SoundBank.DryClick,-9);
            Cue(.75f,SoundBank.Hammer,-9);
            Cue(.84f,SoundBank.Load,-4);
        }
        var (world,dir) = rig.LoadPoint;
        var at = ToLocal(world);
        var into = (GlobalBasis.Inverse()*dir).Normalized();
        if (rocket) at += TubeOffset(n,GlobalBasis.Inverse()*rig.Recoil.GlobalBasis.Orthonormalized());
        var supply = AmmoView.Station(rig);
        var ammo = supply + Vector3.Up*AmmoView.FeedHeight(_weapon);
        var axis = GlobalBasis.Inverse()*rig.Recoil.GlobalBasis.Orthonormalized();
        if (gun) Mechanism(at,axis,p,active);
        if (count == 0) return;

        var loader = _men[0];
        var rest = mortar ? new Vector3(1.82f,supply.Y-.39f,supply.Z+.825f)
            : rocket ? new Vector3(-.78f,1.29f,supply.Z) : new Vector3(.65f,0,supply.Z);
        float yaw = mortar ? 0 : rocket ? -Mathf.Pi/2 : Mathf.Pi/2;
        var seat = at - into*(RoundSize(_weapon).Length*.5f+.045f);
        // Keep the gunner out of the recoil path while the tube settles.
        var post = mortar ? new Vector3(.56f,rest.Y,rest.Z+.055f)
            : rocket ? new Vector3(seat.X-.53f,rest.Y,seat.Z)
            : new Vector3(.51f,0,seat.Z);
        var motion = Plan(_weapon,u);
        float approach = motion.Walk, push = motion.Insert, retreat = motion.Return;
        float travel = approach-retreat;
        var finish = post;
        if (!mortar) finish.Z = at.Z+.48f;
        if (gun) finish.Z = 1.88f;
        float turn = mortar ? Mathf.Pi/2*travel : yaw;
        bool heavy = gun || _weapon == WeaponId.Mortar120;
        float reach = motion.Bend, lift = motion.Raise, free = motion.Release;
        float brace = lift*(1-free);
        float crouch = motion.Duck;
        var pose = Pose.Stand with { HipsY=.86f, Torso=-7, Head=5 };
        pose = Pose.Lerp(pose,Pose.PickUp with { HipsY = rocket ? .775f : .69f },reach);
        pose = Pose.Lerp(pose,Pose.LoadUp with { HipsY=.89f,Torso=mortar ? -10 : gun ? -10 : -14,Head=mortar ? 24 : 9 },brace);
        pose.HipsY -= motion.Weight*(1-reach)*(heavy ? .074f : .045f);
        pose.Torso -= motion.Weight*(1-reach)*(heavy ? 8 : 5);
        pose.Head += motion.Look*(1-reach);
        if (gun) pose.Torso += 4*reach;
        pose = Pose.Lerp(pose,Pose.Cover with { Torso=-23 },crouch);
        if (gun)
        {
            float ram = Part(p,.63f,.687f)-Part(p,.71f,.805f);
            finish.Z += .57f*ram;
            pose.HipsY -= .115f*(Part(p,.515f,.564f)-Part(p,.575f,.628f));
            pose.Torso -= ram*(12+13*Part(p,.715f,.75f));
        }
        var pos = rest.Lerp(post,travel)+(finish-post)*(push*(1-retreat));

        float detour = rocket ? .195f : 0;
        if (push == 0 || retreat > 0) pos.X -= detour*Mathf.Sin(travel*Mathf.Pi);
        loader.WorkHands = null;
        if (gun && push >= 1 && retreat == 0)
        {
            var basePost = new Vector3(.51f,0,1.88f);
            Stride(loader,pos,turn,(finish.Z-basePost.Z)/.57f,basePost,basePost+Vector3.Back*.57f,yaw,yaw,2,ref pose);
        }
        else if (!mortar && push > 0 && retreat == 0)
            Stride(loader,pos,turn,push,post,finish,yaw,yaw,4,ref pose);
        else
            Stride(loader,pos,turn,travel,rest,retreat > 0 ? finish : post,yaw,mortar ? Mathf.Pi/2 : yaw,mortar ? 5 : rocket ? 6 : 8,ref pose,detour);

        float span = RoundSize(_weapon).Length;
        var carried = loader.Transform * new Vector3(0,1.12f+.035f*Mathf.Sin(approach*Mathf.Tau),
            mortar ? -.645f+.074f*Part(u,.395f,.485f) : rocket ? -.585f : -.54f);
        var held = carried.Lerp(ammo,reach).Lerp(seat,lift);
        // Pull vertically before crossing the rim. Settle briefly against the guide.
        held.Y += (rocket ? .19f : .064f)*Mathf.Sin(reach*Mathf.Pi);
        if (!mortar) held.Y += .078f*Mathf.Sin(lift*Mathf.Pi);
        // Lift the fins clear of the rim before tipping the bomb tail first.
        var nose = Vector3.Forward;
        if (mortar)
        {
            nose = nose.Slerp(-into,Part(u,.25f,.485f));
            // Hoist along the bore before swinging across the rim. Keep
            // the tail outside its plane until both hands are over the tube.
            float clearance = Mathf.Max(0,(held-seat).Dot(into));
            held -= into*(clearance*Part(u,.387f,.49f));
            held.Y += .022f*Mathf.Sin(lift*Mathf.Pi);
        }
        else nose = nose.Slerp(into,lift);
        // Free fall starts at rest and accelerates through the muzzle.
        float fall = Mathf.Clamp((u-.697f)/.063f,0,1);
        float slide = mortar ? fall*fall : push;
        held += into*((span+.06f)*slide);
        _round.Transform = new(Basis.LookingAt(nose,Mathf.Abs(nose.Y)>.999f ? Vector3.Back : Vector3.Up),held);
        _round.Visible = active && u >= pickup && push < 1;
        Gripped = _round.Visible && (!mortar || u <= .697f);
        BothHands = Gripped && push <= .04f;
        if (active && u > pickup-.12f && free < 1)
        {
            float r = RoundSize(_weapon).Radius+.025f;
            Vector3 left, right;
            if (mortar)
            {
                var across = loader.Basis.X;
                left = held-across*r-nose*.085f;
                right = held+across*r+nose*.078f;
                var lip = seat;
                left = left.Lerp(lip-across*.31f,free);
                right = right.Lerp(lip+across*.31f,free);
            }
            else
            {
                float grip = Mathf.Min(.255f,span*.29f);
                var edge = held + (rocket ? Vector3.Left : Vector3.Right)*r;
                var rear = edge-nose*grip;
                var guide = (edge+nose*grip).Lerp(at-into*.17f+(rocket ? Vector3.Left : Vector3.Right)*.29f,Part(push,.04f,.26f));
                rear = rear.Lerp(held-nose*(span/2+.035f),Part(push,.18f,.59f));
                if (rocket)
                {
                    left = guide.Lerp(held-nose*(span/2+.035f),Part(push,.67f,.94f));
                    right = rear.Lerp(at+new Vector3(-.31f,-.2f,.45f),Part(push,.86f,1));
                }
                else
                {
                    // The near hand takes the base as it crosses the tray.
                    left = rear.Lerp(at+new Vector3(.35f,-.2f,.48f),Part(push,.62f,.93f));
                    right = guide.Lerp(held-nose*(span/2+.035f),Part(push,.32f,.63f));
                }
            }
            Hands(loader,left,right,Part(u,pickup-.12f,pickup-.005f)*(1-free));
        }
        float tension = !active ? 1-Part(_sinceShot,.05f,.25f)
            : p >= .86f ? Part(p,.86f,.955f) : 1-Part(p,.023f,.115f);
        if (gun && (active || tension > 0))
        {
            if (active) Drill(loader,p,axis,1);
            if (tension > 0)
            {
                var palm = loader.Transform * new Vector3(.18f,1.18f,-.46f);
                palm += Vector3.Back*(.33f*Part(_sinceShot,0,.085f)*(1-Part(_sinceShot,.1f,.32f)));
                Hands(loader,loader.Transform*new Vector3(-.26f,.89f,-.22f),palm,tension);
            }
        }
        Present(loader,pose,0,dt);
        if (gun)
        {
            var anchor = _cord.Position;
            var hand = ToLocal(loader.Palm(false));
            float slack = 1-tension;
            var end = (anchor+new Vector3(.12f,-.42f,.17f)).Lerp(hand,tension);
            end.X += slack*.065f*Mathf.Sin(28*_sinceShot)*Mathf.Exp(-4*_sinceShot);
            _cord.Transform = new(Basis.LookingAt(end-anchor,Vector3.Up).ScaledLocal(new(1,1,end.DistanceTo(anchor))),anchor);
        }
        for (int i=1;i<count;i++)
        {
            var man = _men[i];
            man.WorkHands = null;
            var stance = Pose.Kneel;
            if (gun && i == 1)
            {
                float join = Part(p,.32f,.59f)-Part(p,.77f,.89f);
                var start = new Vector3(-.69f,0,2.23f);
                var end = new Vector3(-.61f,0,1.97f);
                stance = Pose.Stand with { HipsY=.88f,Torso=-12-16*join*Part(p,.63f,.686f),Head=9 };
                Stride(man,start.Lerp(end,join),-Mathf.Pi/2,join,start,end,-Mathf.Pi/2,-Mathf.Pi/2,2,ref stance);
                if (active) Drill(man,p,axis,-1);
            }
            else if (i == 1 || (gun && i==2))
            {
                var elevation = ToLocal(WeaponRig.HandleOf(rig.ElevationWheel));
                var traverse = ToLocal(WeaponRig.HandleOf(rig.TraverseWheel));

                man.Position = new(rig.TraverseWheel.Position.X*rig.Scale.X-.57f,0,
                    (rig.TraverseWheel.Position.Z+rig.ElevationWheel.Position.Z)*rig.Scale.X*.5f);
                man.Rotation = new(0,-Mathf.Pi/2,0);
                stance = Pose.Stand with { HipsY=.9f,Torso=-11 };
                Hands(man,elevation.Z<traverse.Z ? elevation : traverse,elevation.Z<traverse.Z ? traverse : elevation,1);
            }
            else
            {
                man.Position = i==2 ? new(3.1f,0,-.35f) : new(-2.65f,0,2.95f);
                man.Face(Vector3.Zero);
                stance = Pose.Lerp(stance,Pose.Cover,Part(p,.72f,.86f)-Part(p,.93f,1));
            }
            Present(man,stance,i,dt);
        }
    }

    // Number from the far column back towards the loader, bottom bank first.
    internal static Vector3 TubeOffset(int index, Basis pod) =>
        pod * new Vector3((1-index%3)*.45f,index<3 ? -.425f : 0,0);

    private readonly record struct Motion(float Walk,float Insert,float Return,float Bend,
        float Raise,float Release,float Duck,float Weight,float Look);

    private static Motion Plan(WeaponId weapon,float t)
    {
        float Ease(float a,float b) => Part(t,a,b);
        float Beat(float a,float b,float c,float d) => Ease(a,b)-Ease(c,d);
        // Keep the eyes ahead of the lift. The pelvis takes the weight before
        // the arms accelerate, then absorbs it again on arrival.
        switch (weapon)
        {
            case WeaponId.RocketLauncher:
                return new(Ease(.24f,.46f),Ease(.51f,.72f),Ease(.735f,1),
                    Beat(.035f,.15f,.155f,.235f),Ease(.32f,.49f),Ease(.72f,.81f),0,
                    Beat(.11f,.17f,.18f,.31f)+Beat(.46f,.51f,.55f,.69f),
                    -18*Beat(0,.1f,.15f,.24f)+9*Beat(.25f,.37f,.54f,.73f));
            case WeaponId.Howitzer152:
                return new(Ease(.314f,.45f),Ease(.465f,.55f),Ease(.845f,.98f),
                    Beat(.145f,.25f,.26f,.34f),Ease(.36f,.455f),Ease(.55f,.57f),0,
                    Beat(.215f,.265f,.27f,.345f)+Beat(.445f,.47f,.475f,.53f),
                    -17*Beat(.1f,.19f,.255f,.317f)-12*Beat(.52f,.56f,.59f,.64f));
            default:
                bool heavy = weapon == WeaponId.Mortar120;
                return new(Ease(.34f,.56f),Ease(.697f,.76f),Ease(.757f,.943f),
                    Beat(.142f,.25f,.26f,heavy ? .38f : .345f),
                    Ease(heavy ? .475f : .505f,.646f),Ease(.697f,.765f),
                    Beat(.741f,.836f,.92f,1),
                    Beat(.21f,.265f,.28f,.37f)+Beat(.435f,.494f,.5f,.61f),
                    -14*Beat(.1f,.2f,.25f,.35f)+10*Beat(.37f,.49f,.65f,.73f));
        }
    }

    private static void Hands(Soldier body, Vector3 left, Vector3 right, float weight)
    {
        var inv = body.Transform.AffineInverse();
        body.WorkHands = (new Vector3(-.31f,.85f,-.2f).Lerp(inv*left,weight),
            new Vector3(.31f,.85f,-.2f).Lerp(inv*right,weight));
    }

    private void Mechanism(Vector3 at, Basis axis, float p, bool active)
    {
        float open = active ? Part(p,.105f,.155f)-Part(p,.8f,.84f)
            : _fired ? Part(_sinceShot,.18f,.28f)-Part(_sinceShot,.9f,1.15f) : 0;
        _block.Transform = new(axis,at+axis*new Vector3(-.54f*open,0,.09f));
        float e = active ? Mathf.Clamp((p-.155f)/.12f,0,1) : Mathf.Clamp((_sinceShot-.28f)/.62f,0,1);
        _case.Visible = _fired && e is > 0 and < 1;
        _case.Transform = new(axis.Rotated(Vector3.Right,e*5),
            at+axis.Z*(-.24f+1.99f*e)+new Vector3(.65f*e,.74f*e-1.79f*e*e,0));
        float feed = Part(p,.57f,.635f);
        float drive = Part(p,.693f,.75f);
        // Index a replacement from below the tray after the case clears.
        float index = Part(p,.245f,.33f);
        var tray = new Vector3(.084f,.835f-.36f*(1-index),1.99f);
        _charge.Visible = active && index > 0 && drive < 1;
        _charge.Transform = new(Basis.Identity.Slerp(axis,feed),tray.Lerp(at+axis.Z*.27f,feed)-axis.Z*.54f*drive);
        float raise = Part(p,.638f,.678f)-Part(p,.78f,.828f);
        float stroke = drive-Part(p,.75f,.79f);
        var rack = new Vector3(-.172f,.75f,1.82f);
        _rod.Transform = new(Basis.Identity.Slerp(axis,raise),rack.Lerp(at+axis.Z*(.52f-.54f*stroke),raise));
        _cord.Visible = _men.Count > 0;
        _cord.Position = at+axis*new Vector3(.36f,0,.18f);
    }

    private void Drill(Soldier man,float p,Basis axis,int side)
    {
        if (side > 0 && p is > .55f and < .655f)
        {
            var c = _charge.Position+Vector3.Right*.14f;
            var old = man.WorkHands;
            Hands(man,c+_charge.Basis.Z*.15f,c-_charge.Basis.Z*.15f,1-Part(p,.633f,.655f));
            if (old is { } from && man.WorkHands is { } to)
            {
                float mix = Part(p,.55f,.57f);
                man.WorkHands = (from.Left.Lerp(to.Left,mix),from.Right.Lerp(to.Right,mix));
            }
        }
        else if (p is > .56f and < .816f)
        {
            var start = _rod.Position+Vector3.Right*(side*.047f);
            var grip = start+_rod.Basis.Z*(side>0 ? .92f : .39f);
            var offset = _rod.Basis.Z*(side*.17f);
            Hands(man,grip+offset,grip-offset,Part(p,side>0 ? .655f : .56f,side>0 ? .678f : .59f)-Part(p,.783f,.816f));
        }
        else if (side < 0 && p < .19f)
        {
            var lever = _block.Position+axis*new Vector3(.06f,0,.1f);
            Hands(man,lever,lever+axis.Z*.16f,Part(p,.055f,.1f)-Part(p,.155f,.19f));
        }
        else if (side>0 && p is >= .816f and < .87f)
        {
            var lever = _block.Position+axis*new Vector3(.33f,0,.1f);
            Hands(man,lever+axis.Z*.15f,lever,Part(p,.816f,.83f)-Part(p,.842f,.87f));
        }
    }

    private static void Stride(Soldier man,Vector3 position,float angle,float phase,Vector3 start,Vector3 end,
        float from,float to,int steps,ref Pose pose,float detour=0)
    {
        man.Position = position;
        man.Rotation = new(0,angle,0);
        float t = Mathf.Clamp(phase,0,1)*steps;
        int k = Mathf.Min((int)t,steps-1);
        float f = t-k;
        float swing = Mathf.Sin(f*Mathf.Pi);
        swing *= swing;
        pose.HipsY = Mathf.Min(.855f,pose.HipsY)-.037f*swing;
        pose.Sway = (k%2==0 ? .035f : -.035f)*swing;
        man.PlantSteps(k,f,steps,start,end,from,to,detour);
    }

    private void Present(Soldier man, Pose pose,int index,float dt)
    {
        float t = _sinceShot-index*.036f;
        float flinch = Part(t,0,.09f)-Part(t,.16f,.39f);
        if (flinch > 0) pose = Pose.Lerp(pose,Reaction(t),flinch);
        man.EarCover = Mathf.Max(flinch,Mathf.Clamp((pose.LElbow-55)/70f,0,1));
        man.AdvanceCrew(pose,dt);
    }

    internal static Pose Reaction(float t)
    {
        float kick = Mathf.Sin(Part(t,0,.28f)*Mathf.Pi);
        return Pose.Cover with { Torso=-38+17*kick,Head=-20-12*kick,HipsY=.44f+.06f*kick };
    }
    internal static (float Radius, float Length) RoundSize(WeaponId w) => w switch
    {
        WeaponId.Mortar82 => (0.065f, 0.55f),
        WeaponId.Mortar120 => (0.085f, 0.7f),
        WeaponId.Howitzer152 => (0.12f, 0.85f),
        _ => (0.12f, 1.6f),
    };

    private static readonly Dictionary<WeaponId, ArrayMesh> Rounds = new();

    /// <summary>A round lying along −Z, centred; the mortar's has a tail with fins, the rocket too.</summary>
    internal static ArrayMesh RoundMesh(WeaponId w)
    {
        if (Rounds.TryGetValue(w, out var mesh)) return mesh;
        var (r, length) = RoundSize(w);
        float h = length / 2;
        bool finned = w != WeaponId.Howitzer152;
        float tail = w is WeaponId.Mortar82 or WeaponId.Mortar120 ? h * 0.15f : h;
        var b = new MeshBuilder();
        b.Tube("metal_tan", new Vector3(0, 0, tail), new Vector3(0, 0, -h * 0.4f), w is WeaponId.Mortar82 or WeaponId.Mortar120 ? r * 0.5f : r, r, 14);
        b.Tube(w == WeaponId.RocketLauncher ? "rocket_tip" : "metal_tan", new Vector3(0, 0, -h * 0.4f), new Vector3(0, 0, -h * 0.88f), r, r * 0.35f, 14);
        b.Tube("brass", new Vector3(0, 0, -h * 0.88f), new Vector3(0, 0, -h), r * 0.3f, r * 0.15f, 10);
        if (tail < h) b.Tube("metal_dark", new Vector3(0, 0, tail), new Vector3(0, 0, h), r * 0.3f, r * 0.3f, 8);
        if (finned)
        {
            b.Box("metal_dark", new Vector3(0, 0, h * 0.88f), new Vector3(r * 2, 0.008f, h * 0.24f), bottom: true);
            b.Box("metal_dark", new Vector3(0, 0, h * 0.88f), new Vector3(0.008f, r * 2, h * 0.24f), bottom: true);
        }
        else b.Tube("brass", new Vector3(0, 0, h * 0.85f), new Vector3(0, 0, h * 0.75f), r * 1.05f, r * 1.05f, 14);
        return Rounds[w] = b.Build(Materials.All);
    }

}

/// <summary>Guards walking the wall walks of a castle, plus one at the gate.</summary>
public partial class SentryView : Node3D
{
    private sealed class Patrol
    {
        public required Soldier Man;
        public required Vector3 A, B;
        public float T, Dir = 1, Pause, Phase;
        public required CastlePart Side;
    }

    private const float WalkSpeed = 1.15f;
    private const float StrideRadians = Mathf.Tau / 1.5f; // one full cycle per 1.5 m
    private readonly List<Patrol> _patrols = new();
    private CastleRuins _ruins = null!;
    private Soldier _gate = null!;
    /// <summary>Living sentries; the one at the gate is the last to fall.</summary>
    public int Count = Balance.GuardCount;

    /// <summary>Where sentry number i is now.</summary>
    public Vector3 PlaceOf(int i) => i == 0 ? _gate.Position : _patrols[Mathf.Min(i, _patrols.Count) - 1].Man.Position;

    public static SentryView Create(Color team, ulong seed, CastleRuins ruins, PlayerLook look = default)
    {
        var v = new SentryView { Name = "Sentries", _ruins = ruins };
        var rng = new System.Random((int)(seed % int.MaxValue));
        float h = CastleModel.WallH, half = CastleModel.Half, run = 16f;
        var walks = new[]
        {
            (new Vector3(-run, h, -half), new Vector3(run, h, -half), CastlePart.North),
            (new Vector3(half, h, -run), new Vector3(half, h, run), CastlePart.East),
            (new Vector3(-half, h, run), new Vector3(-half, h, -run), CastlePart.West),
        };
        foreach (var (a, b, side) in walks)
        {
            var man = Soldier.Create(team, Outfit.Sentry, (float)rng.NextDouble() * 10, look);
            v.AddChild(man);
            v._patrols.Add(new Patrol
            {
                Man = man, A = a, B = b, Side = side,
                T = (float)rng.NextDouble(), Dir = rng.Next(2) == 0 ? 1 : -1, Phase = (float)rng.NextDouble() * Mathf.Tau,
            });
        }

        // Gate guard: stands outside the gate next to the torch.
        var guard = Soldier.Create(team, Outfit.Sentry, 3.3f, look);
        guard.Position = new Vector3(3.6f, 0, half + 4.6f);
        guard.Rotation = new Vector3(0, Mathf.Pi, 0); // faces south, away from the castle
        guard.Snap(Pose.Guard);
        v.AddChild(guard);
        v._gate = guard;
        return v;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        float dt = (float)delta;
        _gate.Visible = Count > 0;
        int number = 0;
        foreach (var p in _patrols)
        {
            bool alive = ++number < Count;
            float length = p.A.DistanceTo(p.B);
            // Nobody walks on a wall that is gone: the guard turns back before a breach
            bool Broken(float t) =>
                _ruins.WallTop(p.Side, p.A.Lerp(p.B, t).Dot(WallView.Along(p.Side))) < CastleModel.WallH - 0.15;
            p.Man.Visible = alive && !Broken(p.T);
            if (p.Man.Visible && p.Pause <= 0 && Broken(p.T + p.Dir * 0.8f / length)) p.Dir = -p.Dir;
            if (p.Pause > 0)
            {
                p.Pause -= dt;
                p.Man.Target = Pose.Guard;
                p.Man.Speed = 4f;
                p.Man.Face(p.Man.Position + WallView.Outward(p.Side));
                continue;
            }
            p.T += p.Dir * WalkSpeed * dt / length;
            if (p.T is > 1 or < 0)
            {
                p.T = Mathf.Clamp(p.T, 0, 1);
                p.Dir = -p.Dir;
                p.Pause = 3.5f; // look out over the battlements before turning back
            }
            p.Phase += WalkSpeed * dt * StrideRadians;
            var pos = p.A.Lerp(p.B, p.T);
            p.Man.Position = pos;
            p.Man.Face(pos + (p.B - p.A) * p.Dir);
            p.Man.Snap(Pose.Patrol(p.Phase));
        }
    }
}
