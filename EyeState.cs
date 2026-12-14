using System;
using System.Drawing;

namespace CrimsonEye {
// Gözün davranışı: bakış, kırpma, uyku, göz bebeği, evre geçişi ve müziğe tepki.
public class EyeState {
    public const int Bands = 24, StageCount = 7, DragonStage = 5, BlackHoleStage = 6;
    const float StormLength = 2.6f, BlinkClose = .07f, BlinkHold = .03f, BlinkOpen = .19f, MorphLength = .75f;
    const float TearCycle = 17, TearLength = 7, WanderAfter = 7, PausedVisible = 20;
    const float NoticeLook = 1.5f, NoticeEnd = 2.2f, NoticeAwake = 5, ShowcaseStage = 40, ShowcaseOpen = 2.4f;
    const float StareLength = 2.1f;

    static readonly float[][] ThemeColors = {
        new[]{1, .075f, .13f}, new[]{.60f, .24f, .95f}, new[]{.10f, .66f, .86f}, new[]{.96f, .60f, .12f}, new[]{.26f, .78f, .36f}
    };

    public readonly Settings S;
    public float Time, X, Y, ViewX, ViewY, Hover, Blink, Storm, Wave = 10;
    public int Stage;
    public float AudioLevel, AudioBass, AudioMid, AudioHigh, AudioBeat, MusicPhase, MusicAmount, BeatWave = 10;
    public readonly float[] Spectrum = new float[Bands], SpectrumTarget = new float[Bands], Color = {1, .075f, .13f};
    public MediaTrack Track;
    public float MediaOpacity, Pupil = .36f, Slit, Morph, Wide, Sleepiness, Breath, Tear = 1;
    public double Idle;
    // Ruh hâli (0-1): Excited ve Calm müzikten, Tired saatten gelir.
    public float Excited, Calm, Tired, Alert, BeatPace, Loudness;
    // Işık (0-1, ekran parlaklığı) ve dikkat (imleç gözün üstündeyken) göz bebeğini ve bakışı etkiler.
    public float Light = .5f, LightTarget = .5f, Attention;
    // Işığın ekrandaki yönü (-1..1); gözdeki yansıma en parlak bölgeye doğru kayar.
    public float LightX, LightY, LightXTarget, LightYTarget;
    // Ekran en düşük parlaklıktayken kapak kapanır; kornea kabarığı bakışla kapak altında gezer.
    public float DarkClose, DarkCloseTarget;
    // Ani merkez bakışı (keskin, kilitli) ve tedirgin kısık an.
    public float Stare, Unease;
    public bool Showcasing { get; private set; }
    public Func<DateTime> Now = () => DateTime.Now;

    readonly Random random = new Random();
    long beatSerial;
    float clickAt = -10, stormAt = -10, blinkAt = -10, lastClick = -10, nextBlink = 3, morphAt = -10;
    float mouseMovedAt, nextLook, nextTwitch, lookX, lookY, twitchX, twitchY, pausedAt = -1000;
    float heard, noticeAt = -100, noticeX, noticeY, showcaseAt, nextShowcase, blinkPace = 1;
    int streak, pendingStage = -1, homeStage;
    float pokeAt = -10, pokeX, pokeY, pokeHit;
    float stareAt = -100, nextStare = 40, saccadeAt = -10, uneaseAt = -10, nextUnease = 6;
    bool pupilMoving;
    bool inCorner, asleep, gazeMoving;
    Point lastMouse;

    public EyeState(Settings settings) {
        S = settings;
        Stage = settings.Mode == 0 ? settings.Stage : settings.Mode - 1;
        Slit = Stage == DragonStage ? 1 : 0;
    }

    // Gözle görülür hareket sürerken kare hızı düşürülmez.
    public bool Animating { get { return Wave < 1.65f || Storm > 0 || Blink > 0 || Morph > 0 || Wide > .02f || Alert > 0 || gazeMoving || pupilMoving || Stare > .02f || Unease > .02f || Math.Abs(DarkCloseTarget - DarkClose) > .003f || (Sleepiness > 0 && Sleepiness < 1); } }
    public bool Sleeping { get { return Sleepiness >= 1; } }
    public float Squint { get { return Hover * (1 - .7f * MediaOpacity) + .3f * Unease; } }
    public float Openness { get { return Math.Max(Wide, Math.Max(.85f * Alert, Math.Max(.92f * Stare, .40f * Excited))); } }
    // Gösteri sırasında evreler kendiliğinden değişir; kaydedilecek olan kullanıcının bıraktığı evredir.
    public int HomeStage { get { return Showcasing ? homeStage : Stage; } }
    public float Fade { get { return Showcasing ? Limit((Time - showcaseAt) / .7f, 0, 1) : 1; } }

    // Sakin şarkıda ve gece kapak ağırlaşır; yazı varken okunacak kadar açık kalır.
    float Heavy {
        get {
            float nod = (float)Math.Pow(Math.Max(0, Math.Sin(Time * .45)), 6);
            return (.17f * Calm + (.22f + .16f * nod) * Tired) * (1 - .55f * MediaOpacity) * (1 - Alert);
        }
    }

    public float Closed {
        get {
            float drowsy = Sleepiness < .6f ? Sleepiness / .6f * .52f + Sleepiness * .22f * (float)Math.Max(0, Math.Sin(Time * 2.1)) : .52f + (Sleepiness - .6f) / .4f * .48f;
            float closed = 1 - (1 - Math.Min(1, drowsy)) * (1 - Heavy);
            if (Showcasing) closed = Math.Max(closed, 1 - Smooth((Time - showcaseAt - .5f) / (ShowcaseOpen - .5f)));
            return Math.Max(Blink, Math.Max(closed, DarkClose));
        }
    }

    float Between(float low, float high) { return low + (high - low) * (float)random.NextDouble(); }
    static float Ease(float dt, float time) { return 1 - (float)Math.Exp(-dt / time); }
    static float Smooth(float v) { v = Limit(v, 0, 1); return v * v * (3 - 2 * v); }
    static float Limit(float value, float low, float high) { return Math.Max(low, Math.Min(high, value)); }

    public void UpdateMedia(MediaTrack playing, float dt) {
        MediaTrack shown = S.SpotifyPanel ? playing : null;
        if (shown != null && shown.Playing) pausedAt = Time;
        if (shown != null && Time - pausedAt > PausedVisible) shown = null;
        float target = shown == null ? 0 : shown.Playing ? 1 : .45f;
        if (shown == null && S.Clock) { shown = ClockText(); target = .8f; }
        if (shown != null) Track = shown;
        MediaOpacity += (target - MediaOpacity) * Ease(dt, .24f);
        if (shown == null && MediaOpacity < .001f) Track = null;

        float[] tone = S.Theme < ThemeColors.Length ? ThemeColors[S.Theme] : playing != null && playing.Color != null ? playing.Color : ThemeColors[0];
        for (int i = 0; i < 3; i++) Color[i] += (tone[i] - Color[i]) * Ease(dt, .5f);
    }

    MediaTrack ClockText() {
        DateTime now = Now();
        long revision = -(now.Ticks / TimeSpan.TicksPerMinute);
        if (Track != null && Track.Revision == revision) return Track;
        return new MediaTrack { Title = now.ToString("HH:mm"), Artist = now.ToString("d MMMM dddd", MediaArtwork.Turkish), Revision = revision, Playing = true };
    }

    static float Follow(float current, float target, float dt, float release) { return current + (target - current) * Ease(dt, target > current ? .022f : release); }

    public void UpdateAudio(AudioFrame frame, float dt) {
        float sense = S.MusicSensitivity / 100f;
        if (!S.Music) frame = new AudioFrame();
        AudioLevel = Follow(AudioLevel, Math.Min(1, frame.Level * sense), dt, .22f);
        AudioBass = Follow(AudioBass, Math.Min(1, frame.Bass * sense), dt, .16f);
        AudioMid = Follow(AudioMid, Math.Min(1, frame.Mid * sense), dt, .20f);
        AudioHigh = Follow(AudioHigh, Math.Min(1, frame.High * sense), dt, .11f);
        AudioBeat = Follow(AudioBeat, frame.Beat, dt, .13f);
        BeatWave += dt;
        if (frame.BeatSerial != beatSerial && frame.Beat > .05f && S.Music && BeatWave > .35f) BeatWave = 0;
        // Vuruş sıklığı (saniyede) ve ses düzeyi birkaç saniyelik ortalamadır.
        BeatPace *= (float)Math.Exp(-dt / 6);
        if (frame.BeatSerial != beatSerial && frame.Beat > .05f) BeatPace += 1 / 6f;
        Loudness += (frame.Level - Loudness) * Ease(dt, 3);
        beatSerial = frame.BeatSerial;
        float style = S.MusicStyle == 0 ? .5f : S.MusicStyle == 2 ? 1.3f : 1;
        MusicAmount = S.Music ? S.MusicPower / 100f * style : 0;
        MusicPhase += (AudioBass * 2.6f + AudioLevel * .8f) * MusicAmount * dt;
        bool audible = S.Music && frame.Level > .001f;
        for (int i = 0; i < Bands; i++) Spectrum[i] = Follow(Spectrum[i], audible ? Math.Min(1, SpectrumTarget[i] * sense) : 0, dt, .16f);
    }

    void UpdateMood(float dt) {
        float energy = .65f * Smooth((BeatPace - .7f) / 1.5f) + .35f * Smooth((Loudness - .25f) / .4f);
        bool music = S.Emotions && S.Music && Loudness > .04f;
        Excited += ((music ? Smooth((energy - .50f) / .35f) : 0) - Excited) * Ease(dt, 2.5f);
        // Şarkının hızı birkaç saniye dinlenmeden sakin sayılmaz.
        heard = music ? heard + dt : 0;
        Calm += ((heard > 7 ? Smooth((.38f - energy) / .30f) : 0) - Calm) * Ease(dt, 4);
        Tired += ((S.Emotions ? Night((float)Now().TimeOfDay.TotalHours) : 0) - Tired) * Ease(dt, 2);
        float age = Time - noticeAt;
        Alert = age >= NoticeEnd ? 0 : Math.Min(1, age / .07f) * (1 - Smooth((age - NoticeLook) / (NoticeEnd - NoticeLook)));
    }

    // 23.00'te başlar, 01.00-05.00 arası tamdır, 07.00'de biter.
    public static float Night(float hour) { return hour >= 12 ? Smooth((hour - 23) / 2) : Math.Min(Smooth((hour + 1) / 2), 1 - Smooth((hour - 5) / 2)); }

    // Bildirim: göz irkilir, bildirimin çıktığı yere bakar, kırpıp işine döner. Uyuyorsa kısa süre uyanır.
    public void Notice(Point at, Rectangle bounds) {
        if (!S.Notices || Time - noticeAt < NoticeEnd + 1) return;
        noticeAt = Time;
        noticeX = Limit((at.X - bounds.Left) / (float)Math.Max(1, bounds.Width) * 2 - 1, -1, 1);
        noticeY = Limit(1 - (at.Y - bounds.Top) / (float)Math.Max(1, bounds.Height) * 2, -1, 1);
        nextBlink = Time + NoticeLook;
    }

    // Ekran koruyucu gösterisi: karanlıkta kapalı başlayan göz açılır, gezinir ve evre evre değişir.
    public void Showcase(bool on) {
        if (on == Showcasing) return;
        if (on) {
            homeStage = Stage;
            showcaseAt = Time;
            nextShowcase = Time + ShowcaseStage;
            nextBlink = Time + ShowcaseOpen + 2;
            Sleepiness = 0;
            asleep = false;
        }
        Showcasing = on;
        if (on) return;
        pendingStage = -1;
        mouseMovedAt = Time;
        if (Stage != homeStage) GoTo(homeStage);
    }

    public void Click() {
        streak = Time - lastClick < 0.43f ? streak + 1 : 1;
        lastClick = clickAt = Time;
        StartBlink();
        Wave = 0;
        if (S.Mode == 0) pendingStage = ((pendingStage >= 0 ? pendingStage : Stage) + 1) % StageCount;
        if (streak >= 3) { stormAt = Time; streak = 0; }
    }

    // Masaüstüne/göze dokununca: irkilme (bebek büyür) ve tıklanan yöne bakış.
    public void Poke(Point at, Rectangle bounds) {
        if (!S.Touch) return;
        float nx = Limit((at.X - bounds.Left) / (float)Math.Max(1, bounds.Width) * 2 - 1, -1, 1);
        float ny = Limit(1 - (at.Y - bounds.Top) / (float)Math.Max(1, bounds.Height) * 2, -1, 1);
        float aspect = bounds.Width / (float)Math.Max(1, bounds.Height);
        pokeHit = Math.Max(0, 1 - (float)Math.Sqrt(nx * nx * aspect * aspect + ny * ny) / (0.5f * S.Scale / 100f));
        pokeX = nx; pokeY = ny; pokeAt = Time;
    }

    public void GoTo(int stage) {
        clickAt = Time;
        StartBlink();
        pendingStage = stage;
    }

    void StartBlink() {
        blinkAt = Time;
        blinkPace = 1 + .9f * Tired;
        // Arada bir çift kırpma olur.
        nextBlink = Time + (random.Next(7) == 0 ? .42f : Between(2.8f, 7.5f));
    }

    void ShowStage(int stage) {
        if (stage == Stage) return;
        Stage = stage;
        morphAt = Time;
    }

    public void Update(float dt, Point mouse, Rectangle bounds) {
        Time += dt;
        float nx = (mouse.X - bounds.Left) / (float)Math.Max(1, bounds.Width) * 2 - 1;
        float ny = 1 - (mouse.Y - bounds.Top) / (float)Math.Max(1, bounds.Height) * 2;
        if (mouse != lastMouse) { lastMouse = mouse; mouseMovedAt = Time; }

        if (Showcasing && S.Mode == 0 && Time > nextShowcase) { nextShowcase = Time + ShowcaseStage; GoTo((Stage + 1) % StageCount); }
        UpdateMood(dt);
        UpdateSleep(dt);
        UpdateGaze(dt, Limit(nx, -1, 1), Limit(ny, -1, 1));

        float aspect = bounds.Width / (float)Math.Max(1, bounds.Height);
        float near = 1 - Math.Min(1, (float)Math.Sqrt(nx * nx * aspect * aspect + ny * ny) / (0.68f * S.Scale / 100));
        Hover += ((S.Squint && !Showcasing ? near : 0) - Hover) * Math.Min(1, dt * 7);
        float wantAttention = S.Touch && Time - mouseMovedAt < 1.8f ? Limit((near - .40f) / .35f, 0, 1) : 0;
        Attention += (wantAttention - Attention) * Math.Min(1, dt * 3.5f);
        Light += (LightTarget - Light) * Ease(dt, 1.1f);
        LightX += (LightXTarget - LightX) * Ease(dt, 1.1f);
        LightY += (LightYTarget - LightY) * Ease(dt, 1.1f);
        DarkClose += (DarkCloseTarget - DarkClose) * Ease(dt, .35f);
        bool corner = nx > 0.88f && ny > 0.88f;
        if ((corner && !inCorner) || (Time > nextBlink && Sleepiness <= 0)) StartBlink();
        inCorner = corner;
        float age = (Time - blinkAt) / blinkPace;
        Blink = age < BlinkClose ? age / BlinkClose : age < BlinkClose + BlinkHold ? 1 : Math.Max(0, 1 - (age - BlinkClose - BlinkHold) / BlinkOpen);
        Blink = Blink * Blink * (3 - 2 * Blink);

        // Evre, kapak kapalıyken değişir.
        if (pendingStage >= 0 && Time - clickAt > BlinkClose * blinkPace) { ShowStage(pendingStage); S.Stage = HomeStage; pendingStage = -1; }
        if (S.Mode > 0) { ShowStage(S.Mode - 1); pendingStage = -1; }
        Morph = Math.Max(0, 1 - (Time - morphAt) / MorphLength);
        Morph *= Morph;

        float stormAge = Time - stormAt;
        Storm = stormAge < StormLength ? (1 - stormAge / StormLength) * (S.Glitch / 100f) : 0;
        Wave = Time - clickAt;
        Tear = Math.Min(1, Time % TearCycle / TearLength);
        UpdatePupil(dt);
    }

    void UpdateSleep(float dt) {
        bool sleep = S.Sleep && Idle > S.SleepMinutes * 60 && AudioLevel < .035f && !Showcasing && Time - noticeAt > NoticeAwake;
        if (asleep && !sleep && Sleepiness > .5f) { Wide = 1; nextBlink = Time + .9f; mouseMovedAt = Time; }
        asleep = sleep;
        Sleepiness = Limit(Sleepiness + (asleep ? dt / 9 : -dt / .28f), 0, 1);
        if (!asleep) Wide *= (float)Math.Exp(-dt / .9f);
        Breath = (.5f + .5f * (float)Math.Sin(Time * (Sleeping ? 1.15f : 1.7f))) * (Sleeping ? 1 : .35f);
    }

    void UpdateGaze(float dt, float mouseX, float mouseY) {
        float targetX = mouseX, targetY = mouseY, speed = 2 + S.Speed * .19f;

        // Ani merkez bakışı: nadir aralıklarla ortaya keskin kilitlenir, kısa süre kımıldamadan tutar.
        if (S.Stares && !asleep && Time - pokeAt > .45f && Time > nextStare) { stareAt = Time; nextStare = Time + Between(45, 120); }
        bool staring = S.Stares && Time - stareAt < StareLength;
        bool locked = false;

        if (Time - pokeAt < .45f) {
            targetX = pokeX;
            targetY = pokeY;
            speed = 30;
        } else if (staring) {
            targetX = 0; targetY = 0; speed = 42; locked = true;
        } else if (Alert > 0 && Time - noticeAt < NoticeLook) {
            targetX = noticeX;
            targetY = noticeY;
            speed = 26;
        } else if (asleep) {
            targetX = .35f * (float)Math.Sin(Time * .7);
            targetY = -.25f + .12f * (float)Math.Sin(Time * .43);
            speed = 3;
        } else {
            bool cursorActive = S.CursorFollow && Time - mouseMovedAt < 2.5f;
            bool idle = Time - mouseMovedAt > WanderAfter;
            if (cursorActive) {
                // İmleci takip: hedef uzaktayken hızlı sıçrama (saccade), sonra yerinde küçük düzeltme.
                targetX = mouseX; targetY = mouseY;
                if (Math.Abs(targetX - X) + Math.Abs(targetY - Y) > .11f && Time > nextLook) { nextLook = Time + Between(.16f, .42f); saccadeAt = Time; }
                speed = Time - saccadeAt < .10f ? 40 : 9;
            } else if (S.Restless && Attention < .3f && (idle || !S.Wander)) {
                // Tedirgin: çoğunlukla kenara kaçamak kısa bakışlar, her biri sıçramayla.
                if (Time > nextLook) {
                    nextLook = Time + Between(.5f, 1.9f);
                    int c = random.Next(10);
                    lookX = c < 5 ? Between(.42f, .86f) * (random.Next(2) * 2 - 1) : c < 7 ? 0 : Between(-.7f, .7f);
                    lookY = Between(-.34f, .44f);
                    saccadeAt = Time;
                }
                targetX = lookX; targetY = lookY;
                speed = Time - saccadeAt < .09f ? 34 : 13;
            } else if (Showcasing || (S.Wander && Attention < .3f && idle)) {
                if (Time > nextLook) {
                    nextLook = Time + Between(1.1f, 4.2f) * (1 - .55f * Excited + .6f * Math.Max(Calm, Tired));
                    int choice = Showcasing ? 3 + random.Next(7) : random.Next(10);
                    lookX = choice < 3 ? mouseX : choice < 5 ? 0 : Between(-.8f, .8f);
                    lookY = choice < 3 ? mouseY : choice < 5 ? 0 : Between(-.5f, .6f);
                }
                targetX = lookX;
                targetY = lookY;
                speed = 24 - 17 * Math.Max(Calm, Tired);
            }
        }

        if (!locked) {
            // Hareketli şarkıda bakış vuruşla birlikte hafifçe sekip yerine döner, sakin şarkıda süzülür.
            float hop = BeatWave < .4f ? (float)Math.Sin(BeatWave / .4f * Math.PI) : 0;
            targetY -= .07f * hop * Excited * Math.Min(1, MusicAmount);
            targetX += .06f * Calm * (float)Math.Sin(Time * .55);
            targetY += .04f * Calm * (float)Math.Sin(Time * .37);
            if (Time > nextTwitch) {
                nextTwitch = Time + Between(.5f, 1.7f);
                twitchX = Between(-.014f, .014f);
                twitchY = Between(-.010f, .010f);
            }
            targetX += twitchX;
            targetY += twitchY;
            if (S.Restless && !asleep) {
                targetX += .006f * ((float)Math.Sin(Time * 29) + .5f * (float)Math.Sin(Time * 53));
                targetY += .005f * ((float)Math.Sin(Time * 37) + .5f * (float)Math.Sin(Time * 61));
            }
        }

        Stare += ((staring ? 1f : 0f) - Stare) * Ease(dt, staring ? .05f : .3f);
        if (S.Restless && !asleep && !staring) {
            if (Time > nextUnease) { nextUnease = Time + Between(4f, 11f); uneaseAt = Time; }
            float u = Math.Max(0, 1 - (Time - uneaseAt) / .45f);
            Unease = u * u;
        } else Unease = 0;

        speed *= 1 + 1.4f * Attention;
        float smooth = 1 - (float)Math.Exp(-dt * speed);
        X += (targetX - X) * smooth;
        Y += (targetY - Y) * smooth;
        // Baş, gözden ağır döner; derinlik kayması bu yavaş izlemeden doğar.
        float turn = Ease(dt, .45f);
        if (Showcasing) { mouseX = .8f * (float)Math.Sin(Time * .19); mouseY = .6f * (float)Math.Sin(Time * .13 + 1); }
        float viewX = staring ? 0 : (asleep ? 0 : mouseX);
        float viewY = staring ? 0 : (asleep ? 0 : mouseY);
        ViewX += (viewX - ViewX) * turn;
        ViewY += (viewY - ViewY) * turn;
        gazeMoving = !asleep && Math.Abs(targetX - X) + Math.Abs(targetY - Y) + Math.Abs(viewX - ViewX) + Math.Abs(viewY - ViewY) > .03f;
    }

    void UpdatePupil(float dt) {
        float calm = Stage == BlackHoleStage ? .42f : .36f;
        calm += .022f * (float)(Math.Sin(Time * 1.3) * Math.Sin(Time * .47)) - .10f * Squint - .08f * Wide - .12f * Alert + .05f * Excited;
        float text = Math.Min(1, MediaOpacity * 2.2f);
        float target = calm + (.66f * S.SpotifySize / 100f - calm) * text;
        target += (AudioBass * .10f + AudioBeat * .045f) * MusicAmount * (1 - .6f * text);
        target += ((S.LightPupil ? .12f * (.55f - Light) : 0) - .038f * Attention) * (1 - text);
        float startle = Math.Max(0, 1 - (Time - pokeAt) / .5f);
        target += .17f * startle * startle * pokeHit;
        target += .05f * Stare;
        target *= 1 - .8f * Morph;
        float next = Limit(target, .08f, .80f);
        pupilMoving = Math.Abs(next - Pupil) > .004f;
        Pupil += (next - Pupil) * Ease(dt, .085f);
        float slit = Stage == DragonStage ? 1 - .12f * AudioBass * MusicAmount : .55f * Squint;
        Slit += (slit * (1 - text) - Slit) * Ease(dt, .18f);
    }
}
}
