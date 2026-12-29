import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Pressable, ScrollView, Text, useWindowDimensions, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import {
  useFindFieldsInfiniteQuery,
  useGetFieldMapQuery,
  type FieldFilters,
} from "@/shared/api/fieldsApi";
import { ErrorText } from "@/shared/auth/ErrorText";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { FilterBar } from "./FilterBar";
import { MapFieldCard } from "./MapFieldCard";
import { mapHtml } from "./mapHtml";
import { MapPage } from "./MapPage";

interface Props {
  params: FieldFilters;
  onOpenList: () => void;
}

export function FieldsMap({ params, onOpenList }: Props) {
  const { t } = useTranslation();
  const { top } = useSafeAreaInsets();
  const { width } = useWindowDimensions();
  const [chosenId, setChosenId] = useState("");
  const map = useGetFieldMapQuery(params, { refetchOnMountOrArgChange: 30 });

  // After an error the points of the previous filters must not stay on the map.
  const points = (map.isError ? map.currentData : map.data) ?? [];
  const complexId = points.some((point) => point.complexId === chosenId) ? chosenId : undefined;

  const fields = useFindFieldsInfiniteQuery(
    { ...params, complexId },
    { skip: !complexId, refetchOnMountOrArgChange: 30 },
  );
  const items = fields.currentData?.pages.flatMap((page) => page.items) ?? [];
  const error = map.error ?? fields.error;

  return (
    <View className="flex-1 bg-[#e4eae0]">
      <MapPage html={mapHtml(points, params)} onMessage={setChosenId} />

      <View
        className="absolute left-0 right-0 top-0 px-5"
        style={{ paddingTop: top + 10, pointerEvents: "box-none" }}
      >
        <FilterBar>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel={t("fields.showList")}
            onPress={onOpenList}
            className="h-12 w-12 items-center justify-center rounded-xl border border-border bg-surface"
          >
            <Icon name="list" />
          </Pressable>
        </FilterBar>
      </View>

      <View className="absolute bottom-4 left-0 right-0" style={{ pointerEvents: "box-none" }}>
        {error ? (
          <View className="mx-5 gap-3 rounded-2xl bg-surface p-4">
            <ErrorText error={error} />
            <Button
              title={t("common.retry")}
              onPress={() => (map.isError ? map.refetch() : fields.refetch())}
            />
          </View>
        ) : map.isSuccess && points.length === 0 ? (
          <View className="mx-5 rounded-2xl bg-surface p-4">
            <Text className="text-center font-body text-base text-text-secondary">
              {t("fields.empty")}
            </Text>
          </View>
        ) : (
          // A complex can have several fields, then the cards are scrolled to the side.
          <ScrollView
            key={complexId}
            horizontal
            showsHorizontalScrollIndicator={false}
            contentContainerStyle={{ gap: 12, paddingHorizontal: 20 }}
          >
            {items.map((field) => (
              <MapFieldCard
                key={field.id}
                field={field}
                from={params.from}
                // The edge of the next card shows that there are more.
                width={items.length === 1 ? width - 40 : width - 70}
              />
            ))}
          </ScrollView>
        )}
      </View>
    </View>
  );
}
