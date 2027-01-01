using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using TextreamWindows.App.Overlay;
using TextreamWindows.App.Services;
using TextreamWindows.Core.Overlay;
using TextreamWindows.Core.Session;
using TextreamWindows.Core.Text;
using TextreamWindows.Speech.Models;
using TextreamWindows.Speech.Audio;
using TextreamWindows.Speech.Follow;
using TextreamWindows.Speech.Recognition;
namespace TextreamWindows.Desktop.Tests.Overlay;

public class PlaybackChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetActiveWindow(IntPtr window);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [Fact]
    public void ExerciseRealRunner()
    {
        if (Environment.GetEnvironmentVariable("REPLAY_MODELS") is not { Length: > 0 } root) return;
        string wav = Environment.GetEnvironmentVariable("REPLAY_WAV")!;
        string output = Path.Combine(Environment.GetEnvironmentVariable("TEXTREAM_SNAPSHOT_DIR")!, "replay.txt");
        File.WriteAllText(output,"");
        void Log(string s) => File.AppendAllText(output,s+Environment.NewLine);
        Exception? failure = null;
        var worker = new Thread(() => {
            try
            {
                var model = SpeechModel.Resolve("A",root,preferFp32:true);
                Log(model.Directory);
                Assert.Throws<FileNotFoundException>(()=>new SpeechEngine(model with { Tokens=Path.Combine(root,"missing.txt") }));
                var prompt = new PromptScript("第一句是个什么时态，加了 ES 是一般现在时，对，后面它时态写上。接着说下一句。");
                var cold=Stopwatch.StartNew();
                var shared=FollowRunners.PrepareAsync().GetAwaiter().GetResult();
                Log($"model-load-ms={cold.ElapsedMilliseconds}");
                string? baseline = null;
                int lastPosition = -1;
                foreach (int stop in new[]{0,-2,220,1450,-1})
                {
                    var sw=Stopwatch.StartNew();
                    var ready=FollowRunners.PrepareAsync().GetAwaiter().GetResult();
                    Assert.Same(shared.Recognizer,ready.Recognizer);
                    var engine=new SpeechEngine(ready.Model,ready.Recognizer);
                    var ms=sw.ElapsedMilliseconds;
                    var session=new PromptSession(prompt,FollowMode.WordTracking,4);
                    var audio=WavFileSource.FromFile(wav);
                    var pipeline=new FollowPipeline(audio,engine,session);
                    if(stop==-1)engine.PartialResult+=_=>throw new InvalidOperationException("test decoder failure");
                    var type=typeof(FollowRunners).GetNestedType("PipelineRunner",BindingFlags.NonPublic)!;
                    using var runner=(IDisposable)Activator.CreateInstance(type,pipeline,audio,engine)!;
                    var tick=type.GetMethod("Tick")!;
                    var stopped=type.GetProperty("HasStopped")!;
                    var view=new OverlayView(OverlayStyle.Floating,28);
                    view.Load(prompt,FollowMode.WordTracking);
                    OverlayWindow? overlay = null;
                    Window? other = null;
                    if (stop == -2)
                    {
                        overlay = new OverlayWindow(OverlayStyle.Floating, new ScreenRect(-4500,-4500,480,240),
                            prompt,FollowMode.WordTracking,24) { ShowActivated=false, HideFromCapture=true };
                        other = new Window { Left=-4490, Top=-4490, Width=420, Height=220,
                            ShowActivated=false, ShowInTaskbar=false, WindowStartupLocation=WindowStartupLocation.Manual };
                        overlay.Show();
                        other.Show();
                        SetActiveWindow(new System.Windows.Interop.WindowInteropHelper(overlay).Handle);
                    }
                    bool switched = false;
                    int switchPosition = 0;
                    var start=sw.ElapsedMilliseconds;
                    long request=0;
                    int progress=-1,changes=0;
                    while(!(bool)stopped.GetValue(runner)!)
                    {
                        var elapsed=sw.ElapsedMilliseconds-start;
                        if(elapsed>13000) throw new TimeoutException("replay");
                        if(stop>0 && elapsed>stop && request==0)
                        {
                            request=sw.ElapsedMilliseconds;
                            type.GetMethod("Stop")!.Invoke(runner,null);
                        }
                        tick.Invoke(runner,null);
                        var pos=pipeline.EffectiveCharacterCount;
                        view.Update(new OverlayStatus(pos,TimeSpan.FromMilliseconds(elapsed),pipeline.AudioLevel,pipeline.IsSpeaking,Heard:pipeline.Heard));
                        view.Measure(new Size(832,504));
                        view.Arrange(new Rect(0,0,832,504));
                        view.UpdateLayout();
                        if(pos!=progress)
                        {
                            progress=pos;
                            changes++;
                            Log($"t={elapsed} progress={pos} heard={pipeline.Heard}");
                        }
                        if (overlay != null && other != null)
                        {
                            var handle = new System.Windows.Interop.WindowInteropHelper(other).Handle;
                            if (!switched && elapsed >= 1800)
                            {
                                SetActiveWindow(handle);
                                switched = true;
                                switchPosition = pos;
                            }
                            overlay.Update(new OverlayStatus(pos,TimeSpan.FromMilliseconds(elapsed),
                                pipeline.AudioLevel,pipeline.IsSpeaking,Heard:pipeline.Heard));
                            var frame = new System.Windows.Threading.DispatcherFrame();
                            overlay.Dispatcher.BeginInvoke(new Action(() => frame.Continue = false),
                                System.Windows.Threading.DispatcherPriority.Background);
                            System.Windows.Threading.Dispatcher.PushFrame(frame);
                            if (switched)
                            {
                                Assert.Equal(handle, GetActiveWindow());
                                Assert.True(overlay.Topmost && !overlay.IsActive && !pipeline.IsPaused);
                                Assert.False(overlay.WasClosedByUser || overlay.TakeTransportRequest());
                                Assert.Null(overlay.TakeJumpRequest());
                            }
                        }
                        Thread.Sleep(35);
                    }
                    var error=type.GetProperty("Error")!.GetValue(runner);
                    Assert.Equal(stop==-1,error!=null);
                    if(stop==0)
                    {
                        Assert.Contains("一般现在时",pipeline.Heard);
                        Assert.True(changes>4 && progress>15);
                        baseline = pipeline.Heard;
                        lastPosition = progress;
                    }
                    if(stop==-2)
                    {
                        ((IOverlay)overlay!).Close();
                        other!.Close();
                        Log($"switched={switched} at={switchPosition} end={progress} same={baseline==pipeline.Heard}");
                        Assert.True(switched && progress > switchPosition);
                        Assert.Equal(baseline,pipeline.Heard);
                        Assert.Equal(lastPosition,progress);
                    }
                    Log($"load={ms} stop={stop} changes={changes} end={sw.ElapsedMilliseconds-start} stopDelay={(request==0?0:sw.ElapsedMilliseconds-request)} error={(error as Exception)?.Message}");
                }
                Log("PASS");
            }
            catch(Exception ex) {failure=ex;Log(ex.ToString());}
        });
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        worker.Join();
        Assert.Null(failure);
    }
}
