using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.EventEmitters;

namespace k8s
{
    // adapted from https://github.com/cloudbase/powershell-yaml/blob/master/powershell-yaml.psm1
    public partial class StringQuotingEmitter : ChainedEventEmitter
    {
        private const string QuotedPattern =
            @"^(\~|null|Null|NULL|true|True|TRUE|false|False|FALSE|y|Y|yes|Yes|YES|on|On|ON|n|N|no|No|NO|off|Off|OFF|-?(0|[0-9]*)(\.[0-9]*)?([eE][-+]?[0-9]+)?)?$";

#if NET8_0_OR_GREATER
        [GeneratedRegex(QuotedPattern)]
        private static partial Regex QuotedRegex();
#else
        // Patterns from https://yaml.org/spec/1.2/spec.html#id2804356 and https://yaml.org/type/bool.html (spec v1.1)
        private static readonly Regex QuotedRegex = new Regex(QuotedPattern);
#endif

        public StringQuotingEmitter(IEventEmitter next)
            : base(next)
        {
        }

        /// <inheritdoc/>
        public override void Emit(ScalarEventInfo eventInfo, IEmitter emitter)
        {
            var typeCode = eventInfo?.Source.Value != null
                ? Type.GetTypeCode(eventInfo.Source.Type)
                : TypeCode.Empty;
            switch (typeCode)
            {
                case TypeCode.Char:
                    if (char.IsDigit((char)eventInfo.Source.Value))
                    {
                        eventInfo.Style = ScalarStyle.DoubleQuoted;
                    }

                    break;
                case TypeCode.String:
                    var val = eventInfo.Source.Value.ToString();
#if NET8_0_OR_GREATER
                    if (QuotedRegex().IsMatch(val))
#else
                    if (QuotedRegex.IsMatch(val))
#endif
                    {
                        eventInfo.Style = ScalarStyle.DoubleQuoted;
                    }
                    else if (val.IndexOf('\n') > -1)
                    {
                        eventInfo.Style = ScalarStyle.Literal;
                    }

                    break;
            }

            base.Emit(eventInfo, emitter);
        }
    }
}
