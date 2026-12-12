
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace CivicSense.Entities
{
    public static class PrivateServiceTypeCatalog
    {
        public const string Other = "Other";

        public static IReadOnlyList<string> StandardTypes
        { get; } = Array.AsReadOnly(new[]
        {
            "Plumbing",
            "Electrical",
            "Cleaning",
            "Appliance Repair",
            "Painting",
            "Carpentry",
            "Home Maintenance"
        });

        public static bool IsStandard(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            foreach (string type in StandardTypes)
            {
                if (string.Equals(
                    type,
                    name.Trim(),
                    StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static (string Name, bool IsCustom) Resolve(
            string? selected,
            string? custom)
        {
            string selection = (selected ?? "").Trim();

            if (selection.Length == 0)
            {
                throw new ValidationException(
                    "Select the type of service provider " +
                    "needed for this private issue.");
            }

            bool isCustom = string.Equals(
                selection,
                Other,
                StringComparison.OrdinalIgnoreCase);

            string resolved = isCustom
                ? (custom ?? "").Trim()
                : selection;

            if (resolved.Length < 3 ||
                resolved.Length > 100)
            {
                throw new ValidationException(
                    "The service provider type must contain " +
                    "3 to 100 characters.");
            }

            foreach (char character in resolved)
            {
                if (char.IsControl(character))
                {
                    throw new ValidationException(
                        "The service provider type contains " +
                        "invalid characters.");
                }
            }

            if (!isCustom &&
                string.Equals(
                    resolved,
                    Other,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException(
                    "Specify your custom provider type.");
            }

            return (resolved, isCustom);
        }
    }
}
