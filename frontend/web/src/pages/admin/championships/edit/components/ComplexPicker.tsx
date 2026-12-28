import { useTranslation } from "react-i18next";
import { useGetComplexesQuery } from "@/shared/api/complexesApi";
import { Chip } from "@/shared/ui/chip";
import { LoadError } from "@/shared/ui/load-error";
import { Loading } from "@/shared/ui/loading";
import type { FormProps } from "../form";

export function ComplexPicker({ form, change, isLocked }: FormProps) {
  const { t } = useTranslation();
  const { data, currentData, isError, refetch } = useGetComplexesQuery({});
  const { complexIds } = form;

  if (isError && !currentData)
    return <LoadError text={t("errors.Client.Unknown")} onRetry={refetch} />;
  if (!data) return <Loading />;

  // A chosen complex can be hidden later, it is still shown to be removed.
  const complexes = data.items.filter(
    (item) => item.status === "Active" || complexIds.includes(item.id),
  );

  function toggle(id: string) {
    change({
      complexIds: complexIds.includes(id)
        ? complexIds.filter((other) => other !== id)
        : [...complexIds, id],
    });
  }

  return (
    <fieldset disabled={isLocked("complexIds")} className="min-w-0">
      <legend className="mb-1.5 text-sm font-semibold">
        {t("admin.championships.fields.complexIds")}
      </legend>
      <div className="flex flex-wrap gap-2">
        {complexes.map(({ id, name }) => (
          <Chip
            key={id}
            isActive={complexIds.includes(id)}
            onClick={() => toggle(id)}
          >
            {name}
          </Chip>
        ))}
      </div>
    </fieldset>
  );
}
