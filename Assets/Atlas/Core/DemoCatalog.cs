using System;
using System.Collections.Generic;

namespace Atlas.Core
{
    /// <summary>
    /// Stable IDs for synthetic stand objects. These are NOT anatomy data.
    /// Scene prefab bindings will use these same IDs.
    /// </summary>
    public static class DemoCatalog
    {
        public const string ObjectAId = "demo.object-a";
        public const string ObjectBId = "demo.object-b";

        public static IReadOnlyList<StructureDefinition> CreateDefinitions()
        {
            return new List<StructureDefinition>
            {
                new StructureDefinition(
                    ObjectAId,
                    "Тестовый объект A",
                    "Синтетическая геометрия для проверки выбора и скрытия."),
                new StructureDefinition(
                    ObjectBId,
                    "Тестовый объект B",
                    "Синтетическая геометрия для проверки взаимодействия с 3D.")
            }.AsReadOnly();
        }

        public static AtlasSession CreateSession()
        {
            return new AtlasSession(CreateDefinitions());
        }
    }
}
