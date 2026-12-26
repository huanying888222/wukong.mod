internal static class JointCases
{
    internal static void Run()
    {
        foreach(bool busy in new[]{false,true})
        Program.Case(busy?"J06":"J05",busy?"字幕关但对白占用时不抢话，记录可导出":"字幕关，真实事件到文字口述再到授权本机导出",()=>
        {
            var temp=Path.Combine(Program.ModRoot,Guid.NewGuid().ToString("N"));
            var desk=Path.Combine(temp,"fake-desktop");
            Directory.CreateDirectory(desk);
            try
            {
                var g=new SettingGroup();
                CaptionSettings.Register(g);
                NarrationSettings.Register(g);
                NarrationFeedbackSettings.Register(g);
                Check.Sequence(new[]{"speech.subtitles","audio.description","audio.description.narration","audio.description.preview","audio.description.feedback","audio.description.export"},g.Items.Select(x=>x.Key),"six options");
                g.Items[0].ApplyBool!(false);
                g.Items[2].ApplyBool!(false);
                NarrationFeedback.Start(temp);
                NarrationFeedbackBridge.Start();
                NarrationStoryWiring.Install();
                NarrationStoryWiring.Install();
                CgSpeaker.CameraSequence=10101201;
                Harness.Apply();
                StoryMediaSignals.NotifyStoryBoundary(10101201,1,true);
                Check.True(!AudioDescriptionHandler.HasFeedback && !Directory.Exists(Path.Combine(temp,"descriptions")),"opt-in only");
                Check.True(g.Items[4].VetoSetBool!(true)==null,"enable");
                g.Items[4].ApplyBool!(true);
                Check.True(AudioDescriptionHandler.HasFeedback,"subscribed");
                var r=ChapterCases.Row("chapters.tsv","start",10101201);
                var m=ChapterCases.FixedMovie(10101201,r[2],int.Parse(r[3]));
                StoryMediaSignals.NotifyStoryBoundary(10101201,1,true);
                m.Move(EMoviePlayState.StartSequencePlaying);
                Harness.Advance(0); Thread.Sleep(120);
                ChapterCases.Pump(m,300,10100);
                if(busy) SubtitleSpeaker.Raise(new VISubfixItem{Showing=true},true);
                m.Player.Position=10.8; Harness.Advance(300);
                StoryMediaSignals.NotifyClosed(10101201,1);
                Check.Equal(busy?0:1,A11yTolk.Spoken.Count,"dialogue");
                Check.True(NarrationFeedback.Enabled,"still enabled: "+string.Join(" ",A11yLog.Warnings));
                g.Items[4].ApplyBool!(false);
                Check.True(!AudioDescriptionHandler.HasFeedback,"unsubscribe");
                StoryMediaSignals.NotifyStoryBoundary(10101201,2,true);
                var folder=Path.Combine(temp,"descriptions");
                using var snapshot=new StreamReader(new FileStream(Directory.GetFiles(folder,"*.log").Single(), FileMode.Open,FileAccess.Read,FileShare.ReadWrite)); string[] lines=snapshot.ReadToEnd().Split('\n');
                Check.True(lines.Count(x=>x.Contains("event=open"))==1 && !lines.Any(x=>x.Contains("instance=2")),"one writer");
                Check.True(lines.Any(x=>x.Contains("result="+(busy?"busy":"reader"))),string.Join(" | ",lines));
                var exported=NarrationFeedbackArchive.Run(folder,desk);
                Check.Equal("ok",exported.Status,"export");
                Check.Equal(1,exported.Scenes,"one scene");
                Check.True(!NarrationFeedback.Enabled,"export stays off");
                Check.Equal(0,GameFrameTick.Entries.Count,"zero timers");
            }
            finally
            {
                NarrationFeedbackBridge.Stop(); NarrationFeedback.Stop(); NarrationStoryWiring.Remove();
            }
        });
    }
}

