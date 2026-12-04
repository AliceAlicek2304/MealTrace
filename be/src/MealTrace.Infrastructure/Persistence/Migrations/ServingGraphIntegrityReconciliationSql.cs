using Microsoft.EntityFrameworkCore.Migrations;

namespace MealTrace.Infrastructure.Persistence.Migrations;

// Shared by the original Graph migration and the post-Photo bridge. A Photo-start script
// applies the bridge first; a later EF update must then be able to record the old Graph ID.
internal static class ServingGraphIntegrityReconciliationSql
{
    internal static void Apply(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $mealtrace$
        DECLARE
            item record;
            actual text;
            valid boolean;
            previous_path text := current_setting('search_path');
        BEGIN
            -- Stable qualification makes pg_get_constraintdef comparable to the definitions
            -- emitted by PostgreSQL itself. Restore the path before EF writes its history row.
            PERFORM set_config('search_path', 'pg_catalog', true);

            FOR item IN SELECT * FROM (VALUES
                ('ServingVersions', 'AK_ServingVersions_ServingId_Id',
                 'UNIQUE ("ServingId", "Id")',
                 'ALTER TABLE public."ServingVersions" ADD CONSTRAINT "AK_ServingVersions_ServingId_Id" UNIQUE ("ServingId", "Id")'),
                ('SourceAllocations', 'CK_SourceAllocations_Quantity_Positive',
                 'CHECK (("Quantity" > (0)::numeric))',
                 'ALTER TABLE public."SourceAllocations" ADD CONSTRAINT "CK_SourceAllocations_Quantity_Positive" CHECK ("Quantity" > 0)'),
                ('ServedDishes', 'CK_ServedDishes_ServedPortions_Positive',
                 'CHECK (("ServedPortions" > 0))',
                 'ALTER TABLE public."ServedDishes" ADD CONSTRAINT "CK_ServedDishes_ServedPortions_Positive" CHECK ("ServedPortions" > 0)'),
                ('IngredientUses', 'CK_IngredientUses_MissingQuantity_Nonnegative',
                 'CHECK ((("MissingQuantity" IS NULL) OR ("MissingQuantity" >= (0)::numeric)))',
                 'ALTER TABLE public."IngredientUses" ADD CONSTRAINT "CK_IngredientUses_MissingQuantity_Nonnegative" CHECK ("MissingQuantity" IS NULL OR "MissingQuantity" >= 0)'),
                ('IngredientUses', 'CK_IngredientUses_Quantity_Positive',
                 'CHECK (("Quantity" > (0)::numeric))',
                 'ALTER TABLE public."IngredientUses" ADD CONSTRAINT "CK_IngredientUses_Quantity_Positive" CHECK ("Quantity" > 0)'),
                ('IngredientUses', 'FK_IngredientUses_IngredientVersions_NutrientVersionId',
                 'FOREIGN KEY ("NutrientVersionId") REFERENCES public."IngredientVersions"("Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."IngredientUses" ADD CONSTRAINT "FK_IngredientUses_IngredientVersions_NutrientVersionId" FOREIGN KEY ("NutrientVersionId") REFERENCES public."IngredientVersions"("Id") ON DELETE RESTRICT'),
                ('IngredientUses', 'FK_IngredientUses_Ingredients_IngredientId',
                 'FOREIGN KEY ("IngredientId") REFERENCES public."Ingredients"("Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."IngredientUses" ADD CONSTRAINT "FK_IngredientUses_Ingredients_IngredientId" FOREIGN KEY ("IngredientId") REFERENCES public."Ingredients"("Id") ON DELETE RESTRICT'),
                ('ServedDishes', 'FK_ServedDishes_RecipeVersions_ActualRecipeVersionId',
                 'FOREIGN KEY ("ActualRecipeVersionId") REFERENCES public."RecipeVersions"("Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."ServedDishes" ADD CONSTRAINT "FK_ServedDishes_RecipeVersions_ActualRecipeVersionId" FOREIGN KEY ("ActualRecipeVersionId") REFERENCES public."RecipeVersions"("Id") ON DELETE RESTRICT'),
                ('ServedDishes', 'FK_ServedDishes_RecipeVersions_PlannedRecipeVersionId',
                 'FOREIGN KEY ("PlannedRecipeVersionId") REFERENCES public."RecipeVersions"("Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."ServedDishes" ADD CONSTRAINT "FK_ServedDishes_RecipeVersions_PlannedRecipeVersionId" FOREIGN KEY ("PlannedRecipeVersionId") REFERENCES public."RecipeVersions"("Id") ON DELETE RESTRICT'),
                ('ServingVersions', 'FK_ServingVersions_MenuVersions_MenuVersionId',
                 'FOREIGN KEY ("MenuVersionId") REFERENCES public."MenuVersions"("Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."ServingVersions" ADD CONSTRAINT "FK_ServingVersions_MenuVersions_MenuVersionId" FOREIGN KEY ("MenuVersionId") REFERENCES public."MenuVersions"("Id") ON DELETE RESTRICT'),
                ('ServingVersions', 'FK_ServingVersions_PortionSettlements_SettlementId',
                 'FOREIGN KEY ("SettlementId") REFERENCES public."PortionSettlements"("Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."ServingVersions" ADD CONSTRAINT "FK_ServingVersions_PortionSettlements_SettlementId" FOREIGN KEY ("SettlementId") REFERENCES public."PortionSettlements"("Id") ON DELETE RESTRICT'),
                ('ServingVersions', 'FK_ServingVersions_ServingVersions_ServingId_PriorVersionId',
                 'FOREIGN KEY ("ServingId", "PriorVersionId") REFERENCES public."ServingVersions"("ServingId", "Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."ServingVersions" ADD CONSTRAINT "FK_ServingVersions_ServingVersions_ServingId_PriorVersionId" FOREIGN KEY ("ServingId", "PriorVersionId") REFERENCES public."ServingVersions"("ServingId", "Id") ON DELETE RESTRICT'),
                ('SourceAllocations', 'FK_SourceAllocations_IngredientSourceEntryVersions_SourceEntry~',
                 'FOREIGN KEY ("SourceEntryVersionId") REFERENCES public."IngredientSourceEntryVersions"("Id") ON DELETE RESTRICT',
                 'ALTER TABLE public."SourceAllocations" ADD CONSTRAINT "FK_SourceAllocations_IngredientSourceEntryVersions_SourceEntry~" FOREIGN KEY ("SourceEntryVersionId") REFERENCES public."IngredientSourceEntryVersions"("Id") ON DELETE RESTRICT')
            ) AS expected(table_name, object_name, definition, ddl)
            LOOP
                SELECT pg_get_constraintdef(c.oid),
                       c.convalidated AND NOT c.condeferrable AND NOT c.condeferred
                  INTO actual, valid
                  FROM pg_constraint c
                 WHERE c.conrelid = format('public.%I', item.table_name)::regclass
                   AND c.conname = item.object_name;
                IF NOT FOUND THEN
                    EXECUTE item.ddl;
                    SELECT pg_get_constraintdef(c.oid),
                           c.convalidated AND NOT c.condeferrable AND NOT c.condeferred
                      INTO actual, valid
                      FROM pg_constraint c
                     WHERE c.conrelid = format('public.%I', item.table_name)::regclass
                       AND c.conname = item.object_name;
                END IF;
                IF actual IS DISTINCT FROM item.definition OR valid IS DISTINCT FROM true THEN
                    RAISE EXCEPTION 'Incompatible Graph constraint %.%: %', item.table_name, item.object_name, actual;
                END IF;
            END LOOP;

            FOR item IN SELECT * FROM (VALUES
                ('SourceAllocations', 'IX_SourceAllocations_IngredientUseId_SourceEntryVersionId', true, '"IngredientUseId", "SourceEntryVersionId"'),
                ('SourceAllocations', 'IX_SourceAllocations_SourceEntryVersionId', false, '"SourceEntryVersionId"'),
                ('ServingVersions', 'IX_ServingVersions_MenuVersionId', false, '"MenuVersionId"'),
                ('ServingVersions', 'IX_ServingVersions_ServingId_PriorVersionId', false, '"ServingId", "PriorVersionId"'),
                ('ServingVersions', 'IX_ServingVersions_SettlementId', false, '"SettlementId"'),
                ('ServedDishes', 'IX_ServedDishes_ActualRecipeVersionId', false, '"ActualRecipeVersionId"'),
                ('ServedDishes', 'IX_ServedDishes_PlannedRecipeVersionId', false, '"PlannedRecipeVersionId"'),
                ('IngredientUses', 'IX_IngredientUses_IngredientId', false, '"IngredientId"'),
                ('IngredientUses', 'IX_IngredientUses_NutrientVersionId', false, '"NutrientVersionId"')
            ) AS expected(table_name, object_name, is_unique, columns_sql)
            LOOP
                SELECT pg_get_indexdef(c.oid), i.indisvalid AND i.indisready AND i.indislive
                  INTO actual, valid
                  FROM pg_class c
                  JOIN pg_namespace n ON n.oid = c.relnamespace
                  JOIN pg_index i ON i.indexrelid = c.oid
                 WHERE n.nspname = 'public' AND c.relname = item.object_name;
                IF NOT FOUND THEN
                    EXECUTE format('CREATE %sINDEX %I ON public.%I USING btree (%s)',
                        CASE WHEN item.is_unique THEN 'UNIQUE ' ELSE '' END,
                        item.object_name, item.table_name, item.columns_sql);
                    SELECT pg_get_indexdef(c.oid), i.indisvalid AND i.indisready AND i.indislive
                      INTO actual, valid
                      FROM pg_class c
                      JOIN pg_namespace n ON n.oid = c.relnamespace
                      JOIN pg_index i ON i.indexrelid = c.oid
                     WHERE n.nspname = 'public' AND c.relname = item.object_name;
                END IF;
                IF actual IS DISTINCT FROM format('CREATE %sINDEX %I ON public.%I USING btree (%s)',
                        CASE WHEN item.is_unique THEN 'UNIQUE ' ELSE '' END,
                        item.object_name, item.table_name, item.columns_sql)
                   OR valid IS DISTINCT FROM true THEN
                    RAISE EXCEPTION 'Incompatible Graph index %: %', item.object_name, actual;
                END IF;
            END LOOP;
            PERFORM set_config('search_path', previous_path, true);
        END $mealtrace$;
        """);
}
