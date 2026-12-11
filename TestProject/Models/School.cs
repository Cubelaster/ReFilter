using System;
using System.Collections.Generic;
using ReFilter.Attributes;

namespace TestProject.Models
{
    class School
    {
        public int Id { get; set; }
        public int IdRange { get; set; }
        [ReFilterProperty]
        public string Name { get; set; }
        [ReFilterProperty]
        public string Address { get; set; }

        [ReFilterProperty(HasSpecialSearch = true)]
        public Country Country { get; set; }

        public List<string> Contacts { get; set; }
        public List<Student> Students { get; set; }

        public double Age { get; set; }
        public DateTime FoundingDate { get; set; }
        public DateOnly ValidOn { get; set; }
        public DateOnly ValidOnSingle { get; set; }

        public bool IsActive { get; set; }

        [ReFilterProperty]
        public Building Building { get; set; }

        [ReFilterProperty]
        public List<Certificate> Certificates { get; set; }
    }
}
