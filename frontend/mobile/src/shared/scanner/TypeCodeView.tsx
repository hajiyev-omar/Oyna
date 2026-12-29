import type { SerializedError } from "@reduxjs/toolkit";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Text, TextInput } from "react-native";
import { Button } from "@/shared/ui/Button";
import { ErrorBox, ScannerHeader, ScannerScreen } from "./ScannerScreen";

const LENGTH = 8;

interface Props {
  complexName: string;
  isLoading: boolean;
  error?: FetchBaseQueryError | SerializedError;
  onCheck: (code: string) => void;
  onBack: () => void;
}

// The camera does not read the code: the staff type the digits that are under the QR.
export function TypeCodeView({ complexName, isLoading, error, onCheck, onBack }: Props) {
  const { t } = useTranslation();
  const [code, setCode] = useState("");

  return (
    <ScannerScreen
      header={
        <ScannerHeader title={t("scanner.typeCode")} subtitle={complexName} onBack={onBack} />
      }
      footer={
        <Button
          variant="lime"
          title={t("scanner.check")}
          disabled={code.length < LENGTH || isLoading}
          onPress={() => onCheck(code)}
        />
      }
    >
      <Text className="font-body text-base text-on-night">{t("scanner.typeHint")}</Text>
      <TextInput
        accessibilityLabel={t("scanner.typeCode")}
        autoFocus
        keyboardType="number-pad"
        placeholder="0000 0000"
        placeholderTextColor="#4d6b5d"
        value={code.replace(/^(\d{4})(?=\d)/, "$1 ")}
        onChangeText={(text) => setCode(text.replace(/\D/g, "").slice(0, LENGTH))}
        className="h-[72px] rounded-2xl border-[1.5px] border-[#4d6b5d] bg-night-surface text-center font-heading text-[32px] text-surface"
      />
      <ErrorBox error={error} />
    </ScannerScreen>
  );
}
