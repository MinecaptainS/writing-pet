using System;
using System.Linq;
using System.Text.RegularExpressions;

// Small, deterministic checks. They reject obvious changes, not all semantic drift.
static class PolishPolicy {
    static readonly Regex Numbers=new Regex(@"(?<![\p{L}\d])(?:[+\-−]\s*)?\d+(?:[.,:]\d+)*(?:\s*(?:[%％]|(?:ms|Hz|kHz|MHz|GB|MB|KB|km|cm|mm|kg)\b|[ap]\.m\.))?");
    static readonly Regex Literals=new Regex(@"`[^`\r\n]+`|\b[A-Za-z]+[A-Z][A-Za-z\d]*\b|\b[A-Z]{2,}\b|\b[A-Za-z][\w-]*\.[Pp][Dd][Ff]\b|\bv\d+(?:\.\d+)+\b");
    static readonly Regex EnglishNegation=new Regex(@"\b(?:not|never|cannot|can’t|can't)\b|n['’]t\b",RegexOptions.IgnoreCase);
    static readonly Regex ChineseNegation=new Regex(@"没有|并未|未能|未曾|不能|并不|不再|并非|从未|不得|不会");
    static readonly Regex Association=new Regex(@"\b(?:correlat\w*|associat\w*)\b|相关",RegexOptions.IgnoreCase);
    static readonly Regex Causation=new Regex(@"\b(?:caus(?:e[ds]?|ing|ation|al(?:ly)?)|(?:lead[s]?|led) to|result(?:s|ed|ing)? in)\b|导致|引起|造成|因果",RegexOptions.IgnoreCase);

    public static int AppendedFrom(string before,string after,string oldRight,string newRight,bool clipped,int start) {
        if(oldRight!=newRight || before.Length==0 || start<=0 || start>=after.Length) return -1;
        if(start==before.Length && after.StartsWith(before,StringComparison.Ordinal)) return start;
        // The limited caret sample can shift left as the user writes another character.
        if(clipped && start>=32 && start<before.Length && before.Length-start<=after.Length-start &&
            string.CompareOrdinal(before,before.Length-start,after,0,start)==0) return start;
        return -1;
    }

    static string Number(string value) {
        return Regex.Replace(value,@"\s+","").Replace('％','%').Replace('−','-');
    }
    public static bool KeepsAnchors(string original,string revised) {
        if(string.IsNullOrWhiteSpace(revised) || string.Equals(original.Trim(),revised.Trim(),StringComparison.Ordinal)) return false;
        if(revised.IndexOfAny(new[]{'\r','\n'})>=0) return false;
        if(!Numbers.Matches(original).Cast<Match>().Select(m=>Number(m.Value))
            .SequenceEqual(Numbers.Matches(revised).Cast<Match>().Select(m=>Number(m.Value)))) return false;
        if(!Literals.Matches(original).Cast<Match>().Select(m=>m.Value)
            .SequenceEqual(Literals.Matches(revised).Cast<Match>().Select(m=>m.Value))) return false;
        return EnglishNegation.IsMatch(original)==EnglishNegation.IsMatch(revised) &&
            ChineseNegation.IsMatch(original)==ChineseNegation.IsMatch(revised) &&
            !(Association.IsMatch(original) && !Causation.IsMatch(original) && Causation.IsMatch(revised));
    }
}
