export function toLocalDigits(input: string) {
  let digits = input.replace(/\D/g, "");
  if (digits.length > 9 && digits.startsWith("994")) digits = digits.slice(3);
  if (digits.startsWith("0")) digits = digits.slice(1);
  return digits.slice(0, 9);
}

export function formatLocal(digits: string) {
  return [digits.slice(0, 2), digits.slice(2, 5), digits.slice(5, 7), digits.slice(7, 9)]
    .filter(Boolean)
    .join(" ");
}

export function maskPhone(phone: string) {
  const digits = phone.slice(-9);
  return `+994 ${digits.slice(0, 2)} ••• ${digits.slice(5, 7)} ${digits.slice(7)}`;
}

export function formatPhone(phone: string) {
  return `+994 ${formatLocal(phone.slice(-9))}`;
}
