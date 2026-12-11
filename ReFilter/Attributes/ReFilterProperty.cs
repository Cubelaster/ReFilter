using System;

namespace ReFilter.Attributes
{
    [AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
    public sealed class ReFilterProperty : Attribute
    {
        public bool UsedForSearchQuery { get; set; } = true;
        public bool HasSpecialFilter { get; set; } = false;
        public bool HasSpecialSort { get; set; } = false;
        /// <summary>
        /// Search for this property is built by the custom IReSearchBuilder instead of the default Contains match
        /// Only applies while UsedForSearchQuery is true, and only on top-level properties of the searched entity
        /// </summary>
        public bool HasSpecialSearch { get; set; } = false;
        public bool Ignore { get; set; } = false;
    }
}
