import { uuid } from "expo";
import { useCameraPermissions } from "expo-camera";
import { router, useIsFocused, useLocalSearchParams } from "expo-router";
import { StatusBar } from "expo-status-bar";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { BackHandler, Text, View } from "react-native";
import { useSafeAreaInsets } from "react-native-safe-area-context";
import { useDispatch } from "react-redux";
import {
  getRefusal,
  isConnectionError,
  useScanTicketMutation,
  type CheckIn,
  type Refusal,
} from "@/shared/api/scannerApi";
import { bakuTime } from "@/shared/lib/format";
import { useScreenOn } from "@/shared/lib/useScreenOn";
import { AllowView } from "@/shared/scanner/AllowView";
import { CameraFrame } from "@/shared/scanner/CameraFrame";
import { checkOffline } from "@/shared/scanner/checkOffline";
import { OfflineNotes } from "@/shared/scanner/OfflineNotes";
import { useOffline } from "@/shared/scanner/offlineSlice";
import { addOfflineEntry } from "@/shared/scanner/offlineWork";
import { RefusedView } from "@/shared/scanner/RefusedView";
import {
  ErrorBox,
  RoundButton,
  ScannerHeader,
  ScannerScreen,
} from "@/shared/scanner/ScannerScreen";
import { serverTimeNow, type SavedDay } from "@/shared/scanner/savedWork";
import { TypeCodeView } from "@/shared/scanner/TypeCodeView";
import { useKeepOfflineDay } from "@/shared/scanner/useKeepOfflineDay";
import { useScannerDay } from "@/shared/scanner/useScannerDay";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { goBack } from "@/shared/ui/ScreenHeader";
import type { AppDispatch } from "@/store/store";

// What is on the screen. The camera works only in the first one.
type Shown =
  | { name: "camera" }
  | { name: "typing" }
  | { name: "allowed"; checkIn: CheckIn }
  // `scannedAt` is in the time of the server.
  | { name: "refused"; refusal: Refusal; scannedAt?: string };

// "OYNA1.{ticketId}." without the code that changes. Empty for typed digits.
const ticketOf = (text: string) => text.slice(0, text.lastIndexOf(".") + 1);

// S-01 with its answers S-02 and S-03.
export default function ScannerCameraScreen() {
  const { t } = useTranslation();
  const { bottom } = useSafeAreaInsets();
  const { complexId } = useLocalSearchParams<{ complexId: string }>();
  const dispatch = useDispatch<AppDispatch>();
  const work = useScannerDay(complexId);
  const { day, saved, isOffline } = work;
  useKeepOfflineDay(day, isOffline);
  const { entries } = useOffline();
  const [scan, { isLoading, error, reset }] = useScanTicketMutation();
  const [view, setView] = useState<Shown>({ name: "camera" });
  const [permission, requestPermission] = useCameraPermissions();
  const [hasTorch, setHasTorch] = useState(false);
  const [enteredName, setEnteredName] = useState("");
  // The last request: the same code after a lost connection is a repeat, not a new scan.
  const last = useRef({ code: "", requestId: "" });
  // The phone of the player is still in front of the camera after the answer.
  const ignored = useRef({ start: "", until: 0 });
  // Under another screen the camera must not work.
  const isFocused = useIsFocused();
  useScreenOn("scanner");

  const isCamera = view.name === "camera";

  // The back button of Android closes the answer, not the scanner.
  useEffect(() => {
    if (isCamera) return;
    const listener = BackHandler.addEventListener("hardwareBackPress", () => {
      reset();
      setView({ name: "camera" });
      return true;
    });
    return () => listener.remove();
  }, [isCamera, reset]);

  async function check(code: string) {
    if (last.current.code !== code || !last.current.requestId) {
      last.current = { code, requestId: uuid.v4() };
    }
    setEnteredName("");
    if (isOffline && saved) return checkHere(saved, code);

    const result = await scan({ ...last.current, complexId });
    if (isConnectionError(result.error) && saved) {
      // The next codes do not wait for the server any more.
      work.refetch();
      reset();
      return checkHere(saved, code);
    }
    const refusal = getRefusal(result.error);
    // The server has answered, so the same code is a new scan next time: the player may be in already.
    if (result.data || refusal) last.current.requestId = "";
    if (result.data) {
      const { player, matchId } = result.data;
      // This phone has let the player in without internet, and the server does not know it yet.
      const entry = entries.find((x) => x.matchId === matchId && x.playerId === player.id);
      if (!entry) return setView({ name: "allowed", checkIn: result.data });
      const { scannedAt, fieldName } = result.data;
      const { enteredAt } = entry;
      const used = { code: "Access.TicketUsed", player, enteredAt, fieldName, matchId };
      return setView({ name: "refused", refusal: used, scannedAt });
    }

    if (refusal) setView({ name: "refused", refusal });
    // The owner has removed this person: the whole screen shows it.
    else if (result.error && "status" in result.error && result.error.status === 403)
      work.refetch();
  }

  // S-01b: the phone checks the code with the saved list.
  function checkHere(list: SavedDay, code: string) {
    last.current.requestId = "";
    const result = checkOffline(list, day ?? list.day, code);
    if ("checkInId" in result && "scannedAt" in result) {
      return setView({ name: "allowed", checkIn: result });
    }
    const scannedAt = serverTimeNow(list);
    setView({ name: "refused", refusal: result as Refusal, scannedAt });
  }

  // The digits are checked again by the server for the moment of the scan, so this is the time of the entry.
  const saveEntry = (matchId: string, player: { id: string; name: string }, scannedAt: string) =>
    dispatch(
      addOfflineEntry(
        {
          matchId,
          playerId: player.id,
          enteredAt: scannedAt,
          code: last.current.code.slice(-8),
          reason: null,
          comment: null,
        },
        player.name,
      ),
    );

  function onScan(text: string) {
    const now = Date.now();
    const { start, until } = ignored.current;
    if (now < until && text.startsWith(start)) {
      // It is ignored until it leaves the picture. After typed digits the first ticket seen is the same one.
      ignored.current = { start: start || ticketOf(text), until: now + 2000 };
      return;
    }
    // Any other QR in the world: there is no need to ask the server.
    if (!text.startsWith("OYNA1.") || text.length > 100) {
      last.current = { code: text, requestId: "" };
      setEnteredName("");
      setView({ name: "refused", refusal: { code: "Access.CodeInvalid" } });
      return;
    }
    check(text);
  }

  // After a decision all codes of this ticket are ignored, after a refusal only this code:
  // the player can refresh the screen and show a new one.
  function backToCamera(isDecided: boolean, name = "") {
    const { code } = last.current;
    ignored.current = {
      start: isDecided ? ticketOf(code) : code,
      until: Date.now() + 4000,
    };
    reset();
    setEnteredName(name);
    setView({ name: "camera" });
  }

  if (view.name === "allowed") {
    const { checkIn } = view;
    return (
      <AllowView
        checkIn={checkIn}
        onLetInOffline={
          saved && (isOffline || !checkIn.checkInId)
            ? () => saveEntry(checkIn.matchId, checkIn.player, checkIn.scannedAt)
            : undefined
        }
        onEntered={() => backToCamera(true, checkIn.player.name)}
        onRejected={() => backToCamera(true)}
        onRefused={(refusal) => setView({ name: "refused", refusal })}
      />
    );
  }

  if (view.name === "refused") {
    const { matchId, player } = view.refusal;
    const { scannedAt } = view;
    return (
      <RefusedView
        key={view.refusal.code}
        refusal={view.refusal}
        onLetInOffline={
          saved && matchId && player && scannedAt
            ? () => saveEntry(matchId, player, scannedAt)
            : undefined
        }
        onReadmitted={(name) => backToCamera(true, name)}
        onRefused={(refusal) => setView({ name: "refused", refusal })}
        onBack={() => backToCamera(false)}
      />
    );
  }

  const complexName = day?.complexName ?? "";
  const isRemoved = work.error && "status" in work.error && work.error.status === 403;

  if (isRemoved || (work.error && !day)) {
    return (
      <ScannerScreen
        header={<ScannerHeader title={t("scanner.title")} subtitle={complexName} onBack={goBack} />}
      >
        <ErrorBox error={work.error} />
        {!isRemoved && <Button variant="lime" title={t("common.retry")} onPress={work.refetch} />}
      </ScannerScreen>
    );
  }

  if (view.name === "typing") {
    return (
      <TypeCodeView
        complexName={complexName}
        isLoading={isLoading}
        error={error}
        onCheck={check}
        onBack={() => {
          reset();
          setView({ name: "camera" });
        }}
      />
    );
  }

  const next = day?.matches.find((match) => Date.parse(match.endsAt) > Date.parse(day.serverTime));

  return (
    <View className="flex-1 bg-night">
      <StatusBar style="light" />
      <ScannerHeader
        title={t("scanner.title")}
        subtitle={[complexName, t("scanner.allFields")].filter(Boolean).join(" · ")}
        onBack={goBack}
      >
        {next && (
          <View className="h-8 flex-row items-center gap-1.5 rounded-full bg-night-surface px-3">
            <Icon name="check" size={16} color="#b8e94a" />
            <Text className="font-body-bold text-sm text-lime">
              {next.entered} / {next.takenSeats}
            </Text>
          </View>
        )}
      </ScannerHeader>

      <View className="mx-5 mb-2">
        <OfflineNotes isOffline={isOffline} saved={saved} unsentCount={work.unsentCount} />
      </View>

      <CameraFrame
        isOn={isFocused}
        permission={permission}
        onAskPermission={requestPermission}
        hasTorch={hasTorch}
        onScan={isLoading || error ? undefined : onScan}
      >
        {enteredName !== "" && (
          <View
            accessibilityLiveRegion="polite"
            className="flex-row items-center gap-2 rounded-xl bg-brand px-3.5 py-3"
          >
            <Icon name="check" size={20} color="#ffffff" />
            <Text className="flex-1 font-body-bold text-sm text-white">
              {t("scanner.entered", { name: enteredName })}
            </Text>
          </View>
        )}
        {error && (
          <>
            <ErrorBox error={error} />
            <Button variant="lime" title={t("scanner.scanAgain")} onPress={reset} />
          </>
        )}
      </CameraFrame>

      <View className="gap-2.5 px-5 pt-4" style={{ paddingBottom: Math.max(bottom, 16) }}>
        <View className="flex-row justify-between gap-2">
          <Text className="font-body text-sm text-on-night">{t("scanner.nextMatch")}</Text>
          <Text className="flex-1 text-right font-body-bold text-sm text-surface">
            {next
              ? `${bakuTime(next.startsAt)} · ${next.fieldName} · ${t("scanner.enteredOf", { entered: next.entered, total: next.takenSeats })}`
              : day && t("scanner.noMatches")}
          </Text>
        </View>
        <View className="flex-row items-center gap-2">
          <View className="flex-1">
            <Button
              variant="lime"
              title={t("scanner.todayMatches")}
              onPress={() =>
                router.push({ pathname: "/scanner/[complexId]/matches", params: { complexId } })
              }
            />
          </View>
          <View className="flex-1">
            <Button
              variant="dark"
              icon="edit"
              title={t("scanner.typeCode")}
              onPress={() => {
                reset();
                setView({ name: "typing" });
              }}
            />
          </View>
          <RoundButton
            icon="torch"
            label={t(hasTorch ? "scanner.torchOff" : "scanner.torchOn")}
            onPress={() => setHasTorch(!hasTorch)}
          />
        </View>
      </View>
    </View>
  );
}
