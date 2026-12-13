namespace CreamBear;

// Only private notes live in the local profile. Cloud records are fetched on demand.
internal sealed record MemoryNote(string Id, string Kind, string Text, string Source,
    long Updated, int Rev=1, bool Locked=false, bool Pending=false);

internal sealed record MemoryChange(string Action, string Id="", int Rev=0, string Kind="",
    string Text="", string Source="manual", bool Locked=false)
{
    public MemoryChange Validate(bool shared)
    {
        if (Action=="list") return new("list");
        if (Action is not ("create" or "edit" or "approve" or "delete" or "lock") ||
            (Action=="approve" && !shared)) throw new InvalidDataException("未知的记忆操作。");
        if (Action!="create" && (!Guid.TryParseExact(Id,"N",out _) || Rev<1))
            throw new InvalidDataException("记忆版本无效，请刷新。");
        if (Action is "lock" or "delete") return new(Action,Id,Rev,Locked:Locked);
        if (Kind is not ("user" or "bear" or "story" or "project" or "promise"))
            throw new InvalidDataException("请选择记忆分类。");
        if (Action=="create" && Source is not ("manual" or "chat" or "journal" or "persona"))
            throw new InvalidDataException("来源无效。");
        if (string.IsNullOrWhiteSpace(Text) || Text.Trim().Length>400 || Text.Contains('\0'))
            throw new InvalidDataException("每条记忆需填写 1 到 400 个字符。");
        return this with {Id=Action=="create"?Guid.NewGuid().ToString("N"):Id,Text=Text.Trim()};
    }

    public List<MemoryNote> Apply(List<MemoryNote> existing)
    {
        var next=existing.ToList();
        var time=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (Action=="list") return next;
        if (Action is "create" or "edit" && next.Any(x=>x.Id!=Id && x.Text==Text && x.Kind==Kind))
            throw new InvalidDataException("同一分类中已有这条记忆。");
        if (Action=="create")
        {
            if (next.Count>=500) throw new InvalidDataException("本机已达 500 条，请先整理记忆。");
            next.Insert(0,new(Id,Kind,Text,Source,time));
            return next;
        }
        var old=next.FirstOrDefault(x=>x.Id==Id);
        if (old==null || old.Rev!=Rev) throw new InvalidDataException("这条记忆已更新，请重新打开。");
        if (old.Locked && Action!="lock") throw new InvalidDataException("请先解锁这条记忆。");
        next.Remove(old);
        if (Action!="delete")
        {
            var changed=Action=="lock" ? old with {Locked=Locked} : old with {Text=Text,Kind=Kind};
            next.Insert(0,changed with {Updated=time,Rev=old.Rev+1});
        }
        return next;
    }
}
