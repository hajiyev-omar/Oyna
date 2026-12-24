import { useTranslation } from "react-i18next";
import { useSignOutMutation } from "@/shared/api/authApi";
import { maskPhone } from "@/shared/lib/phone";
import { Button } from "@/shared/ui/button";
import { ErrorText } from "./ErrorText";

export function NoAccess({ phone }: { phone: string }) {
  const { t } = useTranslation();
  const [signOut, { isLoading, error }] = useSignOutMutation();

  return (
    <div className="flex flex-col gap-4">
      <p role="alert" className="rounded-xl bg-danger-bg p-4 text-sm">
        {t("auth.noAccess", { phone: maskPhone(phone) })}
      </p>
      <ErrorText error={error} />
      <Button disabled={isLoading} onClick={() => signOut()}>
        {t("auth.otherAccount")}
      </Button>
    </div>
  );
}
