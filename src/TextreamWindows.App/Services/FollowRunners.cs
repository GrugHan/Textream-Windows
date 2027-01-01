using System.Diagnostics;
using TextreamWindows.Core.Session;
using TextreamWindows.Core.Text;
using TextreamWindows.Speech.Audio;
using TextreamWindows.Speech.Follow;
using TextreamWindows.Speech.Models;
using TextreamWindows.Speech.Recognition;

namespace TextreamWindows.App.Services;

/// <summary>三種模式怎麼跑：定速捲動只要計時器；有講話才捲要麥克風、不要模型；逐字追蹤要麥克風加模型 A（fp32，第 1 節）。</summary>
public static class FollowRunners
{
    // One model per process. Every session gets a fresh stream and decoder queue.
    private static readonly object ModelLock = new();
    private static Task<(SpeechModel Model, SherpaOnnx.OnlineRecognizer Recognizer)>? _warm;

    public static Task<(SpeechModel Model, SherpaOnnx.OnlineRecognizer Recognizer)> PrepareAsync()
    {
        lock (ModelLock)
        {
            if (_warm is null || _warm.IsFaulted)
                _warm = Task.Run(() =>
                {
                    var model = SpeechModel.Resolve("A", preferFp32: true);
                    var rec = new SherpaOnnx.OnlineRecognizer(model.ToRecognizerConfig());
                    using var probe = rec.CreateStream();
                    if (probe.Handle == IntPtr.Zero)
                    {
                        rec.Dispose();
                        throw new InvalidOperationException("语音模型加载失败，请检查 models 文件夹。");
                    }
                    return (model, rec);
                });
            return _warm;
        }
    }

    private static async Task<SpeechEngine> OpenStreamAsync()
    {
        var ready = await PrepareAsync().ConfigureAwait(false);
        return new SpeechEngine(ready.Model, ready.Recognizer);
    }

    /// <summary>從講稿位置 <paramref name="startAt"/> 開始（瓦基在編輯器放的游標、或上次停下的地方）。</summary>
    public static async Task<IFollowRunner> StartAsync(PromptScript prompt, FollowMode mode, double scrollSpeed, MicrophoneInfo? microphone, int startAt, SpeechLanguage language)
    {
        var session = new PromptSession(prompt, mode, scrollSpeed, language: language);
        session.JumpTo(startAt, 0); // 還沒開始時跳：Start 會從這裡重新起算
        if (mode == FollowMode.Classic)
        {
            return new TimerRunner(session);
        }
        if (microphone is null)
        {
            throw new InvalidOperationException("找不到麦克风。插上麦克风后重新打开 Textream。");
        }

        ISpeechEngine engine = mode == FollowMode.WordTracking
            ? await OpenStreamAsync()
            : new NullSpeechEngine();
        MicrophoneCapture? source = null;
        try
        {
            source = new MicrophoneCapture(microphone);
            return new PipelineRunner(new FollowPipeline(source, engine, session), source, engine);
        }
        catch
        {
            source?.Dispose();
            engine.Dispose();
            throw;
        }
    }

    /// <summary>定速捲動：只有計時器，時間用 Stopwatch。</summary>
    private sealed class TimerRunner : IFollowRunner
    {
        private readonly PromptSession _session;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _stopped;

        public TimerRunner(PromptSession session)
        {
            _session = session;
            _session.Start(0);
        }

        public int Progress => _session.EffectiveCharacterCount;

        public bool IsSpeaking => false;

        public float AudioLevel => 0;

        public bool HasStopped => _stopped || _session.IsFinished;

        public Exception? Error => null;

        public bool IsPaused { get; private set; }

        public string Heard => "";

        public void Tick() => _session.Tick(_clock.Elapsed.TotalSeconds);

        public void Pause()
        {
            _session.Pause();
            IsPaused = true;
        }

        public void Resume()
        {
            if (IsPaused)
            {
                _session.Resume(_clock.Elapsed.TotalSeconds);
                IsPaused = false;
            }
        }

        public void JumpTo(int characterOffset) => _session.JumpTo(characterOffset, _clock.Elapsed.TotalSeconds);

        public void Stop()
        {
            _session.Pause();
            _stopped = true;
        }

        public void Dispose()
        {
        }
    }

    /// <summary>麥克風 → 引擎 → session。讀完就自己把麥克風關掉。</summary>
    private sealed class PipelineRunner : IFollowRunner
    {
        private readonly FollowPipeline _pipeline;
        private readonly IAudioSource _source;
        private readonly ISpeechEngine _engine;
        private volatile bool _hasStopped;
        private bool _stopping;
        private Exception? _error;

        public PipelineRunner(FollowPipeline pipeline, IAudioSource source, ISpeechEngine engine)
        {
            _pipeline = pipeline;
            _source = source;
            _engine = engine;
            _pipeline.Stopped += error =>
            {
                _error = error;
                _hasStopped = true;
            };
            _pipeline.Start();
        }

        public int Progress => _pipeline.EffectiveCharacterCount;

        public bool IsSpeaking => _pipeline.IsSpeaking;

        public float AudioLevel => _pipeline.AudioLevel;

        public bool HasStopped => _hasStopped;

        public Exception? Error => _error;

        public bool IsPaused => _pipeline.IsPaused;

        public string Heard => _pipeline.Heard;

        public void Pause() => _pipeline.Pause();

        public void Resume() => _pipeline.Resume();

        public void JumpTo(int characterOffset) => _pipeline.JumpTo(characterOffset);

        public void Tick()
        {
            if (_stopping || _hasStopped) return;
            if (_engine.Completion.IsFaulted)
            {
                Stop();
                return;
            }
            _pipeline.Tick();
            if (Progress >= _pipeline.Session.Prompt.CharacterCount)
            {
                Stop();
            }
        }

        public void Stop()
        {
            if (_stopping || _hasStopped) return;
            _stopping = true;
            if (_engine is SpeechEngine engine) engine.DiscardPending();
            _pipeline.Stop();
        }

        public void Dispose()
        {
            _pipeline.Dispose();
            _source.Dispose();
            _engine.Dispose();
        }
    }
}
