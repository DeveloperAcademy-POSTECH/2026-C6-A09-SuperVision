using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SuperVision.ReachData {
    // JsonUtility can instantiate absent inline reference fields. Preserve JSON presence
    // explicitly rather than turning missing regions/coordinates into zero-filled objects.
    internal sealed class ReachJsonPresence {
        internal char Kind;
        internal Dictionary<string,ReachJsonPresence> Fields;
        internal List<ReachJsonPresence> Items;
        static readonly ReachJsonPresence Null=new ReachJsonPresence{Kind='0'}, Number=new ReachJsonPresence{Kind='n'}, String=new ReachJsonPresence{Kind='s'}, Bool=new ReachJsonPresence{Kind='b'};
        internal ReachJsonPresence Field(string name) {ReachJsonPresence value;return Fields!=null&&Fields.TryGetValue(name,out value)?value:null;}
        internal bool HasObject(string name) {var v=Field(name);if(v==null||v.Kind=='0') return false;if(v.Kind!='o') throw new InvalidDataException("Expected object: "+name);return true;}
        internal ReachJsonPresence Object(string name) {if(!HasObject(name)) throw new InvalidDataException("Missing object: "+name);return Field(name);}
        internal List<ReachJsonPresence> Array(string name) {var v=Field(name);if(v==null||v.Kind!='a') throw new InvalidDataException("Missing array: "+name);return v.Items;}
        internal void Position() {foreach(var name in new[]{"x","y","z"}) if(Field(name)==null||Field(name).Kind!='n') throw new InvalidDataException("Missing numeric coordinate: "+name);}
        internal static ReachJsonPresence Parse(string json) {var parser=new Parser(json);var node=parser.Read(0);parser.Space();if(parser.Index!=json.Length||node.Kind!='o') throw new InvalidDataException("Invalid JSON root");return node;}
        sealed class Parser {
            readonly string Text;internal int Index;
            internal Parser(string text) {Text=text??throw new InvalidDataException("Null JSON");}
            internal void Space() {while(Index<Text.Length&&(Text[Index]==' '||Text[Index]=='\n'||Text[Index]=='\r'||Text[Index]=='\t')) Index++;}
            bool Take(char c) {Space();if(Index<Text.Length&&Text[Index]==c){Index++;return true;}return false;}
            void Expect(char c) {if(!Take(c)) throw new InvalidDataException("Invalid JSON at "+Index);}
            string ReadString() {
                Expect('"');var value=new StringBuilder();
                while(Index<Text.Length) {
                    char c=Text[Index++];if(c=='"') return value.ToString();if(c<32) throw new InvalidDataException("Control character in JSON");
                    if(c!='\\') {value.Append(c);continue;}
                    if(Index>=Text.Length) break;char escape=Text[Index++];
                    switch(escape) {
                        case '"':case '\\':case '/':value.Append(escape);break;
                        case 'b':value.Append('\b');break;case 'f':value.Append('\f');break;case 'n':value.Append('\n');break;case 'r':value.Append('\r');break;case 't':value.Append('\t');break;
                        case 'u':
                            if(Index+4>Text.Length) throw new InvalidDataException("Invalid unicode escape");
                            ushort code;if(!ushort.TryParse(Text.Substring(Index,4),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out code)) throw new InvalidDataException("Invalid unicode escape");
                            value.Append((char)code);Index+=4;break;
                        default:throw new InvalidDataException("Invalid JSON escape");
                    }
                }
                throw new InvalidDataException("Unterminated JSON string");
            }
            internal ReachJsonPresence Read(int depth) {
                if(depth>96) throw new InvalidDataException("JSON nesting limit");Space();if(Index>=Text.Length) throw new InvalidDataException("Incomplete JSON");
                char c=Text[Index];
                if(c=='{') {
                    Index++;var node=new ReachJsonPresence{Kind='o',Fields=new Dictionary<string,ReachJsonPresence>(StringComparer.Ordinal)};
                    if(Take('}')) return node;
                    do {Space();var key=ReadString();Expect(':');if(node.Fields.ContainsKey(key)) throw new InvalidDataException("Duplicate JSON key");node.Fields.Add(key,Read(depth+1));if(Take('}')) return node;}while(Take(','));
                    throw new InvalidDataException("Invalid object separator");
                }
                if(c=='[') {
                    Index++;var node=new ReachJsonPresence{Kind='a',Items=new List<ReachJsonPresence>()};if(Take(']')) return node;
                    do {node.Items.Add(Read(depth+1));if(Take(']')) return node;}while(Take(','));throw new InvalidDataException("Invalid array separator");
                }
                if(c=='"') {ReadString();return String;}
                int start=Index;while(Index<Text.Length&&Text[Index]!=','&&Text[Index]!=']'&&Text[Index]!='}'&&!char.IsWhiteSpace(Text[Index])) Index++;
                string token=Text.Substring(start,Index-start);
                if(token=="null") return Null;if(token=="true"||token=="false") return Bool;
                // JsonUtility performs value parsing; this pass retains type/presence and rejects non-finite numbers.
                double number;if(token.Length==0||!double.TryParse(token,NumberStyles.Float,CultureInfo.InvariantCulture,out number)||double.IsInfinity(number)||double.IsNaN(number)) throw new InvalidDataException("Invalid JSON value");
                return Number;
            }
        }
    }
}
