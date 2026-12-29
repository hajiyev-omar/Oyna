import { useState } from "react";
import { Image, ScrollView, Text, useWindowDimensions, View } from "react-native";
import { fieldPhotoUrl } from "@/shared/api/fieldsApi";
import { Pitch } from "./Pitch";

interface Props {
  photoIds: string[];
  indoor: boolean;
  height: number;
}

export function PhotoGallery({ photoIds, indoor, height }: Props) {
  const { width } = useWindowDimensions();
  const [index, setIndex] = useState(0);

  return (
    <View className={indoor ? "bg-brand" : "bg-[#2f6b4a]"} style={{ height }}>
      {photoIds.length > 0 ? (
        <ScrollView
          horizontal
          pagingEnabled
          showsHorizontalScrollIndicator={false}
          scrollEventThrottle={32}
          onScroll={(event) => setIndex(Math.round(event.nativeEvent.contentOffset.x / width))}
        >
          {photoIds.map((photoId) => (
            <Image
              key={photoId}
              source={{ uri: fieldPhotoUrl(photoId) }}
              style={{ width, height }}
            />
          ))}
        </ScrollView>
      ) : (
        <View className="flex-1 items-center justify-end pb-[54px]">
          <View className="h-[97px]" style={{ transform: [{ scale: 1.36 }] }}>
            <Pitch />
          </View>
        </View>
      )}
      {photoIds.length > 1 && (
        <View className="absolute bottom-9 right-5 h-[26px] justify-center rounded-lg bg-ink/75 px-2.5">
          <Text className="font-body-bold text-xs text-surface">
            {index + 1} / {photoIds.length}
          </Text>
        </View>
      )}
    </View>
  );
}
