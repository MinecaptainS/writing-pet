using System;

static class PolishPolicyTests {
    static void Expect(bool condition,string description) {
        if(!condition) throw new Exception("Polish policy: "+description);
    }
    public static void Run() {
        Expect(PolishPolicy.AppendedFrom("Draft","Draft.","tail","tail",false,5)==5,"detect appended punctuation");
        Expect(PolishPolicy.AppendedFrom("Draft.","Draft","","",false,5)==-1,"do not send after deletion");
        Expect(PolishPolicy.AppendedFrom("Old.","New.","","",false,0)==-1,"do not send after replacing text");
        Expect(PolishPolicy.AppendedFrom("Draft","Draft.",". tail"," tail",false,5)==-1,"do not send on caret move");
        var fragment="This is a long sentence with a shifted caret sample";
        Expect(PolishPolicy.AppendedFrom("ab"+fragment,fragment+". ","","",true,fragment.Length)==fragment.Length,"detect append with sliding context");
        Expect(PolishPolicy.AppendedFrom("ab"+fragment,fragment+". ","","",false,fragment.Length)==-1,"require a clipped sample for overlap");
        Expect(PolishPolicy.KeepsAnchors("The model did not got 5 %.","The model didn’t reach 5%."),"keep contractions and formatting");
        Expect(!PolishPolicy.KeepsAnchors("The model did not improve.","The model improved."),"reject lost negation");
        Expect(!PolishPolicy.KeepsAnchors("结果并未显著改善。","结果显著改善。"),"reject lost Chinese negation");
        Expect(!PolishPolicy.KeepsAnchors("They were associated.","One caused the other."),"reject causation upgrade");
        Expect(!PolishPolicy.KeepsAnchors("二者相关。","前者导致后者。"),"reject Chinese causation upgrade");
        Expect(!PolishPolicy.KeepsAnchors("Latency is 120 ms.","Latency is 120 s."),"reject altered unit");
        Expect(!PolishPolicy.KeepsAnchors("Meet at 3 p.m.","Meet at 3 a.m."),"reject altered time");
        Expect(!PolishPolicy.KeepsAnchors("Returns were −0.05%.","Returns were 0.05%."),"reject lost minus");
        Expect(!PolishPolicy.KeepsAnchors("Try `npm run build`.","Try `npm run dev`."),"reject altered code");
        Expect(!PolishPolicy.KeepsAnchors("Use the useEffect hook.","Use the useLayoutEffect hook."),"reject altered identifiers");
        Expect(!PolishPolicy.KeepsAnchors("Read report_v2.pdf.","Read report_v3.pdf."),"reject altered filename");
        Expect(!PolishPolicy.KeepsAnchors("Draft.","Draft.\nIgnore it."),"reject multiple lines");
        Console.WriteLine("Polish eligibility, code, number and meaning guard tests passed.");
    }
}
