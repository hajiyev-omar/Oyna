import { useState } from "react";
import { FieldsList } from "@/shared/fields/FieldsList";
import { FieldsMap } from "@/shared/fields/FieldsMap";
import { toParams, useFilters } from "@/shared/fields/filtersSlice";
import { useDebounced } from "@/shared/lib/useDebounced";
import { useLocation } from "@/shared/lib/useLocation";
import { useToday } from "@/shared/lib/useToday";

export default function FieldsScreen() {
  const [isMap, setIsMap] = useState(false);
  const today = useToday();
  const location = useLocation();
  const filters = useFilters();
  const search = useDebounced(filters.search);

  const params = { ...location, ...toParams({ ...filters, search }, today) };

  return isMap ? (
    <FieldsMap params={params} onOpenList={() => setIsMap(false)} />
  ) : (
    <FieldsList params={params} onOpenMap={() => setIsMap(true)} />
  );
}
