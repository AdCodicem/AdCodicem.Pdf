import java.io.PrintStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.stream.Collectors;
import java.util.stream.Stream;
import net.codecrete.qrbill.generator.Address;
import net.codecrete.qrbill.generator.AlternativeScheme;
import net.codecrete.qrbill.generator.Bill;
import net.codecrete.qrbill.generator.QRBill;
import net.codecrete.qrbill.generator.QRBillValidationError;
import net.codecrete.qrbill.generator.ValidationResult;

/**
 * SwissQRBill as a referee of the texts of Swiss QR codes: what it reads in each, and what it finds wrong.
 *
 * Run from its source inside the SwissQRBill referee container (SwissQrBillRefereeContainer.cs); the answer is one JSON document on standard
 * output, read by SwissQrBillReferee.cs. Nothing here is the library's code.
 *
 *     FILE    texts in UTF-8, each ended by U+001E: for each the messages of its validation, each its type, its field and its key; and, where it
 *             reads, the text written again from what was read, and its fields by name, those with nothing left out
 */
public final class SwissQrBillReferee {
    public static void main(String[] arguments) throws Exception {
        String[] texts = Files.readString(Path.of(arguments[0])).split("\u001E");
        String answers = Stream.of(texts).map(SwissQrBillReferee::read).collect(Collectors.joining(",", "[", "]"));
        new PrintStream(System.out, true, StandardCharsets.UTF_8).print(answers);
    }

    private static String read(String text) {
        try {
            Bill bill = QRBill.decodeQrCodeText(text);
            ValidationResult result = QRBill.validate(bill);
            String written = result.isValid() ? quote(QRBill.encodeQrCodeText(bill)) : "null";
            return "{\"messages\":" + messages(result) + ",\"written\":" + written + ",\"fields\":" + fields(bill) + "}";
        } catch (QRBillValidationError error) {
            return "{\"messages\":" + messages(error.getValidationResult()) + ",\"written\":null,\"fields\":{}}";
        }
    }

    private static String messages(ValidationResult result) {
        return list(result.getValidationMessages().stream()
            .map(message -> message.getType() + " " + message.getField() + " " + message.getMessageKey()).toList());
    }

    private static String fields(Bill bill) {
        Map<String, String> fields = new LinkedHashMap<>();
        fields.put("account", bill.getAccount());
        address("creditor", bill.getCreditor(), fields);
        fields.put("amount", bill.getAmount() == null ? null : bill.getAmount().toPlainString());
        fields.put("currency", bill.getCurrency());
        address("debtor", bill.getDebtor(), fields);
        fields.put("referenceType", bill.getReferenceType());
        fields.put("reference", bill.getReference());
        fields.put("message", bill.getUnstructuredMessage());
        fields.put("billingInformation", bill.getBillInformation());
        AlternativeScheme[] schemes = bill.getAlternativeSchemes();
        for (int index = 0; schemes != null && index < schemes.length; index++) {
            fields.put("alternativeScheme" + (index + 1), schemes[index].getInstruction());
        }
        return fields.entrySet().stream()
            .filter(field -> field.getValue() != null && !field.getValue().isEmpty())
            .map(field -> quote(field.getKey()) + ":" + quote(field.getValue()))
            .collect(Collectors.joining(",", "{", "}"));
    }

    private static void address(String party, Address address, Map<String, String> fields) {
        if (address != null) {
            fields.put(party + "Name", address.getName());
            fields.put(party + "Street", address.getStreet());
            fields.put(party + "BuildingNumber", address.getHouseNo());
            fields.put(party + "PostalCode", address.getPostalCode());
            fields.put(party + "Town", address.getTown());
            fields.put(party + "Country", address.getCountryCode());
        }
    }

    private static String list(List<String> values) {
        return values.stream().map(SwissQrBillReferee::quote).collect(Collectors.joining(",", "[", "]"));
    }

    private static String quote(String text) {
        return text.chars()
            .mapToObj(character -> character < ' ' || character == '"' || character == '\\' ? String.format("\\u%04x", character) : String.valueOf((char) character))
            .collect(Collectors.joining("", "\"", "\""));
    }
}
