import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useRequestCodeMutation, useSignInMutation } from "@/shared/api/authApi";
import { formatLocal, maskPhone, toLocalDigits } from "@/shared/lib/phone";
import { Button } from "@/shared/ui/button";
import { Field } from "@/shared/ui/field";
import { ErrorText } from "./ErrorText";

export function PhoneForm() {
  const { t } = useTranslation();

  const [digits, setDigits] = useState("");
  const [code, setCode] = useState("");
  const [isCodeStep, setIsCodeStep] = useState(false);
  const [secondsLeft, setSecondsLeft] = useState(0);

  const [requestCode, codeRequest] = useRequestCodeMutation();
  const [signIn, signInRequest] = useSignInMutation();

  const phone = "+994" + digits;
  const isLoading = codeRequest.isLoading || signInRequest.isLoading;

  useEffect(() => {
    if (secondsLeft === 0) return;
    const timer = setTimeout(() => setSecondsLeft(secondsLeft - 1), 1000);
    return () => clearTimeout(timer);
  }, [secondsLeft]);

  function clearErrors() {
    codeRequest.reset();
    signInRequest.reset();
  }

  function changePhone(text: string) {
    setDigits(toLocalDigits(text));
    setCode("");
    setIsCodeStep(false);
    setSecondsLeft(0);
    clearErrors();
  }

  function changeCode(text: string) {
    const onlyDigits = text.replace(/\D/g, "");
    setCode(onlyDigits.slice(0, 6));
  }

  async function sendCode() {
    clearErrors();
    const { data, error } = await requestCode(phone);

    if (data) {
      setCode("");
      setSecondsLeft(data.resendInSeconds);
      setIsCodeStep(true);
    }

    const tooManyRequests = error && "status" in error && error.status === 429;
    if (tooManyRequests) setIsCodeStep(true);
  }

  function handleSubmit(event: FormEvent) {
    event.preventDefault();
    if (isCodeStep) {
      clearErrors();
      signIn({ phone, code });
    } else {
      sendCode();
    }
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-6">
      <Field
        id="phone"
        label={t("auth.phone")}
        prefix="+994"
        type="tel"
        autoComplete="tel-national"
        placeholder="00 000 00 00"
        value={formatLocal(digits)}
        onChange={(event) => changePhone(event.target.value)}
        pattern="\d{2} \d{3} \d{2} \d{2}"
        required
        autoFocus
      />

      {isCodeStep && (
        <div className="flex flex-col gap-1.5">
          <Field
            id="code"
            label={t("auth.code")}
            inputMode="numeric"
            autoComplete="one-time-code"
            placeholder={t("auth.codePlaceholder")}
            value={code}
            onChange={(event) => changeCode(event.target.value)}
            pattern="\d{6}"
            required
            autoFocus
          />
          <p className="text-xs leading-4 text-text-secondary">
            {t("auth.codeSent", { phone: maskPhone(phone) })} ·{" "}
            {secondsLeft > 0 ? (
              formatTime(secondsLeft)
            ) : (
              <button
                type="button"
                className="-my-3 py-3 font-semibold text-brand"
                disabled={isLoading}
                onClick={sendCode}
              >
                {t("auth.resend")}
              </button>
            )}
          </p>
        </div>
      )}

      <ErrorText error={codeRequest.error ?? signInRequest.error} />

      <Button type="submit" disabled={isLoading}>
        {isCodeStep ? t("auth.submit") : t("auth.getCode")}
      </Button>
    </form>
  );
}

function formatTime(seconds: number) {
  const minutes = Math.floor(seconds / 60);
  const rest = String(seconds % 60).padStart(2, "0");
  return `${minutes}:${rest}`;
}
