import { useTranslation } from "react-i18next";
import { useSignOutMutation } from "@/shared/api/authApi";
import { SmallButton } from "@/shared/ui/small-button";
import { ErrorText } from "./ErrorText";

export function SignOutButton() {
  const { t } = useTranslation();
  const [signOut, { isLoading, error }] = useSignOutMutation();

  return (
    <>
      <ErrorText error={error} />
      <SmallButton
        variant="outline"
        disabled={isLoading}
        onClick={() => signOut()}
      >
        {t("common.signOut")}
      </SmallButton>
    </>
  );
}
