// Rail Restrictions for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Globalization;

namespace RailRestrictions.Systems
{
    /// <summary>
    /// A text key from the translations plus its arguments ({0}, {1} ...), resolved when shown: in the
    /// game's language for the window, in English for the log. Arguments may be messages themselves.
    /// </summary>
    public sealed class Message
    {
        private readonly string m_Key;
        private readonly string m_Literal;
        private readonly object[] m_Args;

        private Message(string key, string literal, object[] args)
        {
            m_Key = key;
            m_Literal = literal;
            m_Args = args;
        }

        public static Message Of(string key, params object[] args) => new Message(key, null, args);

        /// <summary>A fixed format that is not translated (e.g. a name with quotes).</summary>
        public static Message Literal(string format, params object[] args) => new Message(null, format, args);

        public string Text => Format(false);

        public string English => Format(true);

        public override string ToString() => Text;

        private string Format(bool english)
        {
            string template = m_Literal ?? (english ? Localization.English(m_Key) : Localization.Get(m_Key));
            var args = new object[m_Args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                args[i] = m_Args[i] is Message inner ? inner.Format(english) : m_Args[i];
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, template, args);
            }
            catch (FormatException)
            {
                // A translation with broken placeholders: use the English text.
                return english || m_Key == null ? template : Format(true);
            }
        }
    }
}
