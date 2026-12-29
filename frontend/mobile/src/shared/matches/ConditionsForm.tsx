import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Switch, Text, View } from "react-native";
import type { Conditions } from "@/shared/api/matchesApi";
import { positions } from "@/shared/api/profileApi";
import { Chip } from "@/shared/ui/Chip";
import { RangeSlider } from "@/shared/ui/RangeSlider";
import { Segments } from "@/shared/ui/Segments";

// The ends of the slider mean "without a limit".
const MIN_RATING = 800;
const MAX_RATING = 2000;
const RATING_STEP = 50;

export interface ConditionsState {
  isOpen: boolean;
  byRequest: boolean;
  ratingFrom: number;
  ratingTo: number;
  position: Conditions["neededPosition"];
}

export const emptyConditions: ConditionsState = {
  isOpen: true,
  byRequest: true,
  ratingFrom: MIN_RATING,
  ratingTo: MAX_RATING,
  position: null,
};

// What the server gets.
export function toConditions(state: ConditionsState): Conditions {
  const { isOpen, byRequest, ratingFrom, ratingTo, position } = state;
  if (!isOpen) return { access: "Closed", ratingMin: null, ratingMax: null, neededPosition: null };

  const hasRating = ratingFrom > MIN_RATING || ratingTo < MAX_RATING;
  return {
    access: byRequest ? "OpenByRequest" : "Open",
    // The server wants both ends or none, from 0 to 5000.
    ratingMin: hasRating ? (ratingFrom > MIN_RATING ? ratingFrom : 0) : null,
    ratingMax: hasRating ? (ratingTo < MAX_RATING ? ratingTo : 5000) : null,
    neededPosition: position,
  };
}

export function fromConditions(conditions: Conditions): ConditionsState {
  const { access, ratingMin, ratingMax, neededPosition } = conditions;
  // An end outside the slider means "without a limit".
  return {
    isOpen: access !== "Closed",
    byRequest: access !== "Open",
    ratingFrom: Math.min(Math.max(ratingMin ?? MIN_RATING, MIN_RATING), MAX_RATING - RATING_STEP),
    ratingTo: Math.max(Math.min(ratingMax ?? MAX_RATING, MAX_RATING), MIN_RATING + RATING_STEP),
    position: neededPosition,
  };
}

interface Props {
  value: ConditionsState;
  onChange: (value: ConditionsState) => void;
}

// Who can join the match.
export function ConditionsForm({ value, onChange }: Props) {
  const { t } = useTranslation();
  const { isOpen, byRequest, ratingFrom, ratingTo, position } = value;

  const change = (changes: Partial<ConditionsState>) => onChange({ ...value, ...changes });

  const hasFrom = ratingFrom > MIN_RATING;
  const hasTo = ratingTo < MAX_RATING;
  const rating =
    hasFrom && hasTo
      ? `${ratingFrom} – ${ratingTo}`
      : hasFrom
        ? `${ratingFrom}+`
        : hasTo
          ? `≤ ${ratingTo}`
          : t("newMatch.anyRating");

  return (
    <>
      <View className="gap-2">
        <Text className="font-body-bold text-sm text-ink">{t("newMatch.whoCanJoin")}</Text>
        <Segments
          options={[
            { value: false, title: t("newMatch.closed") },
            { value: true, title: t("newMatch.open") },
          ]}
          value={isOpen}
          onChange={(isOpen) => change({ isOpen })}
        />
      </View>

      {isOpen && (
        <View className="rounded-2xl border border-border bg-surface px-4 py-1">
          <View className="border-b border-surface-muted pt-3">
            <Row title={t("newMatch.rating")} hint={t("newMatch.ratingHint")}>
              <Text className="font-body-bold text-base text-ink">{rating}</Text>
            </Row>
            <RangeSlider
              label={t("newMatch.rating")}
              min={MIN_RATING}
              max={MAX_RATING}
              step={RATING_STEP}
              from={ratingFrom}
              to={ratingTo}
              onChange={(ratingFrom, ratingTo) => change({ ratingFrom, ratingTo })}
            />
          </View>
          <View className="gap-2 border-b border-surface-muted py-3">
            <Text className="font-body text-base text-ink">{t("newMatch.position")}</Text>
            <View className="flex-row flex-wrap gap-2">
              {positions.map((item) => (
                <Chip
                  key={item}
                  title={t(`profile.positions.${item}`)}
                  selected={position === item}
                  onPress={() => change({ position: item })}
                />
              ))}
              <Chip
                title={t("newMatch.anyPosition")}
                selected={position === null}
                onPress={() => change({ position: null })}
              />
            </View>
          </View>
          <View className="py-3">
            <Row title={t("newMatch.byRequest")} hint={t("newMatch.byRequestHint")}>
              <Switch
                accessibilityLabel={t("newMatch.byRequest")}
                value={byRequest}
                onValueChange={(byRequest) => change({ byRequest })}
                trackColor={{ true: "#187a41", false: "#8a948c" }}
                thumbColor="#ffffff"
              />
            </Row>
          </View>
        </View>
      )}
    </>
  );
}

function Row({ title, hint, children }: { title: string; hint: string; children: ReactNode }) {
  return (
    <View className="flex-row items-center justify-between gap-3">
      <View className="flex-1">
        <Text className="font-body text-base text-ink">{title}</Text>
        <Text className="font-body text-xs text-text-secondary">{hint}</Text>
      </View>
      {children}
    </View>
  );
}
