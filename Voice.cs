using System.Speech.Recognition;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace CreamBear;

internal sealed class Voice(Action<object> post, System.Windows.Threading.Dispatcher dispatcher)
{
    SpeechRecognitionEngine? input;
    static IEnumerable<VoiceInformation> Chinese =>
        SpeechSynthesizer.AllVoices.Where(v=>v.Language.StartsWith("zh-",StringComparison.OrdinalIgnoreCase));

    public void List()
    {
        try
        {
            post(new {type="voices",voices=Chinese.OrderByDescending(v=>v.Id.Contains("Kangkang",StringComparison.OrdinalIgnoreCase))
                .Select(v=>new {v.Id,v.DisplayName}).ToArray()});
        }
        catch { post(new {type="voices",voices=Array.Empty<object>()}); }
    }

    // Windows generates a WAV in memory. No SSML, network synthesis or audio cache.
    public static async Task<byte[]> Render(string text,string id,string style,int speed)
    {
        using var synth=new SpeechSynthesizer();
        synth.Voice=Chinese.FirstOrDefault(v=>v.Id==id) ?? Chinese.FirstOrDefault()
            ?? throw new InvalidDataException("请先在 Windows 语言设置安装中文语音。");
        var (pitch,pace)=style switch {
            "bright" => (1.19,1.09), "soft" => (1.04,.90), "natural" => (1.0,1.0), _ => (1.12,1.0)
        };
        synth.Options.AudioPitch=pitch;
        synth.Options.SpeakingRate=pace*Math.Clamp(speed,75,135)/100;
        using var stream=await synth.SynthesizeTextToStreamAsync(text);
        if(stream.Size>8000000)throw new InvalidDataException("这段话太长了，请缩短后重试。");
        using var reader=new DataReader(stream.GetInputStreamAt(0));
        var bytes=new byte[await reader.LoadAsync((uint)stream.Size)];
        reader.ReadBytes(bytes);
        return bytes;
    }

    public void Stop()
    {
        var previous=input;
        input=null;
        if(previous==null)return;
        try {previous.RecognizeAsyncCancel();} catch(InvalidOperationException) {}
        previous.Dispose();
    }

    static SpeechRecognitionEngine CreateEngine(bool wake)
    {
        var info=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(x=>x.Culture.Name=="zh-CN")
            ?? throw new InvalidDataException("请在 Windows 语言设置安装中文（简体）语音识别组件。");
        var engine=new SpeechRecognitionEngine(info);
        try
        {
            if(wake)
            {
                var phrase=new GrammarBuilder {Culture=info.Culture};
                phrase.Append("小熊小熊");
                engine.LoadGrammar(new Grammar(phrase));
            }
            else engine.LoadGrammar(new DictationGrammar());
            engine.InitialSilenceTimeout=TimeSpan.FromSeconds(wake?60:12);
            engine.EndSilenceTimeout=TimeSpan.FromMilliseconds(650);
            engine.EndSilenceTimeoutAmbiguous=TimeSpan.FromMilliseconds(1000);
            return engine;
        }
        catch { engine.Dispose(); throw; }
    }

    public static string CheckWave(byte[] wav,bool wake)
    {
        using var engine=CreateEngine(wake);
        using var stream=new MemoryStream(wav);
        engine.SetInputToWaveStream(stream);
        var result=engine.Recognize(TimeSpan.FromSeconds(5));
        return result==null?"unrecognized":$"{result.Text} ({result.Confidence:F2})";
    }

    public void Listen(string ticket,bool wake)
    {
        Stop();
        try
        {
            var engine=input=CreateEngine(wake);
            engine.SpeechHypothesized+=(_,e)=>{
                if(!wake)dispatcher.InvokeAsync(()=>{
                    if(input==engine)post(new {type="hearing",ticket,text=e.Result.Text});
                });
            };
            engine.RecognizeCompleted+=(_,e)=>{
                dispatcher.InvokeAsync(()=>{
                    if(input!=engine)return;
                    input=null;
                    engine.Dispose();
                    var ok=!e.Cancelled && e.Error==null;
                    var result=ok?e.Result:null;
                    post(new {type="heard",ticket,ok,text=result?.Text??"",confidence=result?.Confidence??0});
                });
            };
            engine.SetInputToDefaultAudioDevice();
            engine.RecognizeAsync(RecognizeMode.Single);
            post(new {type="listening",ticket,wake});
        }
        catch
        {
            Stop();
            throw;
        }
    }
}
