using System;
using System.Collections.Generic;
using System.Linq;

namespace MediGuard.Models.ViewModels
{
    public class NotificationFeedViewModel
    {
        public List<NotificationItemViewModel> Items { get; set; } = new();

        public int ActionCount => Items.Count(i => i.NeedsAction);

        public List<NotificationItemViewModel> Activity => Items.Where(i => !i.NeedsAction).ToList();
    }

    public class NotificationItemViewModel
    {
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public string Icon { get; set; } = "bi-bell";

        /// <summary>"danger", "warning", "success" or "info" - maps to the alert colour used in the feed.</summary>
        public string Tone { get; set; } = "info";
        public string? LinkUrl { get; set; }
        public string? LinkLabel { get; set; }
        public DateTime AtUtc { get; set; }
        public bool NeedsAction { get; set; }

        public string WhenText => OrderPresentation.Stamp(AtUtc);
    }
}
