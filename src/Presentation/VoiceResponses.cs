using Vintagestory.API.Util;

namespace Aura;

// Follow EntityTalkUtil's 1.22/1.23 contours with a private RNG. Calling Talk on the
// live player would replace unfinished speech and roll a different phrase on each client.
internal static class VoiceResponses
{
    internal static VoiceNote[] Make(EnumTalkType type,Random rng,float pitch,float delay,float sampleLength)
    {
        float Rand()=>(float)rng.NextDouble();
        (int count,float gap)=type switch
        {
            EnumTalkType.Meet => (rng.Next(2,12),.13f),
            EnumTalkType.Hurt or EnumTalkType.Hurt2 => (rng.Next(2,5),.07f),
            EnumTalkType.Smallhurt => (rng.Next(1,3),.08f),
            EnumTalkType.Death => (1,.3f),
            EnumTalkType.Idle => (rng.Next(3,15),.1f),
            EnumTalkType.IdleShort => (rng.Next(3,7),.1f),
            EnumTalkType.Laugh => ((int)(rng.Next(4,8)*Math.Max(1,pitch)),.2f),
            EnumTalkType.Purchase => (rng.Next(2,4),.15f),
            EnumTalkType.Goodbye => (rng.Next(2,4),.07f),
            EnumTalkType.Complain => (rng.Next(10,22),.09f),
            EnumTalkType.Thrust or EnumTalkType.Shrug => (1,.15f),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        var notes=new VoiceNote[count];
        float start=gap;
        int word=0;
        for (int i=0;i<count;i++,word++)
        {
            float t=(float)i/count, p, next=gap;
            float length=.1f+Rand()*Rand()*.5f;
            void Pause(float seconds)
            {
                if (word<=1 || Rand()>=.35f) return;
                next=seconds*delay;
                word=0;
            }
            VoiceNote Note(float a,float b,float v,float w,float duration,bool vibrato=false) =>
                new(start,duration,a,b,v,w,vibrato ? 8/MathF.Tau : 0,vibrato ? .05f : 0);
            switch (type)
            {
                case EnumTalkType.Meet:
                    p=.75f+.5f*Rand()+t/3;
                    notes[i]=Note(p,p*1.5f,.75f,.75f,length);
                    Pause(.15f);
                    break;
                case EnumTalkType.Idle:
                case EnumTalkType.IdleShort:
                    notes[i]=Note(.75f+.25f*Rand(),.75f+.25f*Rand(),.75f,.75f,length);
                    Pause(.35f);
                    break;
                case EnumTalkType.Complain:
                    p=.75f+.5f*Rand();
                    notes[i]=Note(p,p+.15f,p,p+.15f,.05f);
                    Pause(.45f);
                    break;
                case EnumTalkType.Laugh:
                    float factor=Math.Min(1,1/(pitch*pitch));
                    p=1.5f+.1f*Rand()-word*factor/20;
                    notes[i]=Note(p,p-.05f,1,.8f,.1f);
                    next=.2f*delay*factor;
                    break;
                case EnumTalkType.Hurt:
                    p=1.75f+.5f*Rand()-t;
                    notes[i]=Note(p,p-.2f,1.5f-t,1.5f-t,length/4);
                    Pause(.25f);
                    break;
                case EnumTalkType.Hurt2:
                    p=1.75f+.4f*Rand()-t;
                    // Vanilla's three-argument call holds pitch and uses its second value as gain.
                    notes[i]=Note(p,p,1.3f-.8f*t,1.3f-.8f*t,length);
                    next=0;
                    break;
                case EnumTalkType.Smallhurt:
                    p=1.75f+.4f*Rand()-t;
                    notes[i]=Note(p,p-.1f,.7f,.4f,length);
                    next=0;
                    break;
                case EnumTalkType.Purchase:
                    notes[i]=Note(1.5f,i==0?1.5f:.9f,1,.8f,length);
                    next=.3f*delay;
                    break;
                case EnumTalkType.Goodbye:
                    p=1.25f-.6f*t;
                    notes[i]=Note(p,p*.9f,.7f,.6f,length);
                    next=.25f*delay;
                    break;
                case EnumTalkType.Death: notes[i]=Note(.75f,.3f,1,.2f,2.3f,true); break;
                case EnumTalkType.Thrust: notes[i]=Note(.5f,.8f,.4f,1,.12f,true); break;
                case EnumTalkType.Shrug: notes[i]=Note(.9f,1.5f,.8f,.8f,.6f); break;
            }
            start+=next+Math.Min(notes[i].Duration,sampleLength)*delay;
        }
        return notes;
    }
}
